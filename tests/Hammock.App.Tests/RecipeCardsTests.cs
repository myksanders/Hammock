using Avalonia.Headless.XUnit;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.RecipeCards;
using Hammock.RecipeCards.Cards;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>
/// The recipe cards (ADR 0060): that every ready-made effect has one, that what a card shows is the effect itself, and that the deck in the
/// app is the one the tool makes and prints without a problem.
/// </summary>
public sealed class RecipeCardsTests : IAsyncLifetime
{
    private readonly TempFolder _temp = new();
    private MainWindowViewModel _vm = null!;

    public ValueTask InitializeAsync()
    {
        _vm = new MainWindowViewModel(new FakeDialogs(), new RecentProjects(_temp.Sub("recent.json")), projects: _temp.Sub("Hammock"));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _vm.DisposeAsync();
        _temp.Dispose();
    }

    [Fact]
    public void Every_ready_made_effect_has_one_card() =>
        Assert.Equal(BuiltInRecipes.All.Select(r => r.Key).Order(StringComparer.Ordinal), AllCards.List.Select(c => c.Key).Order(StringComparer.Ordinal));

    /// <summary>After an effect or an illustration is changed, running the tool makes the deck again (tools/recipe-cards/README.md).</summary>
    [AvaloniaFact]
    public void The_deck_in_the_app_is_what_the_tool_makes()
    {
        var shipped = ShippedProjects.RecipeCards().Where(f => !f.Key.StartsWith("fonts/", StringComparison.Ordinal)).ToDictionary();
        var made = Deck.Files(AllCards.List);

        Assert.Equal(made.Keys, shipped.Keys.Order(StringComparer.Ordinal));
        Assert.All(made, f => Assert.Equal(System.Text.Encoding.UTF8.GetString(f.Value), System.Text.Encoding.UTF8.GetString(shipped[f.Key])));
    }

    [AvaloniaFact]
    public void Each_cards_look_is_the_ready_made_effect_and_its_last_step_is_the_finished_one()
    {
        var project = new ExampleGame(ShippedProjects.RecipeCards()).Project;
        foreach (var card in AllCards.List)
        {
            var recipe = BuiltInRecipes.All.Single(r => r.Key == card.Key).Recipe;
            var front = Assert.Single(project.Templates.Values, t => t.Name == Hammock.App.ViewModels.NodeText.Recipe(card.Key));
            Assert.Contains(front.Looks.SelectMany(l => l.Graph.Nodes), n => n.Inner is { } inner && Same(inner, recipe.Graph));

            var parts = card.Steps[^1].Split(':');
            var last = recipe.Graph.Nodes.Where(n => n.Kind == parts[0]).ElementAt(parts.Length > 1 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - 1 : 0);
            var output = recipe.Graph.Nodes.Single(n => n.Kind == LookGraph.GroupOutputKind);
            var gives = recipe.Graph.Links.Single(l => l.To == output.Id && l.Input == "Picture").From;
            if (recipe.Graph.Find(gives)!.Kind == LookGraph.GroupInputKind)
            {
                gives = recipe.Graph.Links.Single(l => l.To == output.Id && l.Input != "Picture").From; // it only raises the layer
            }

            Assert.True(last.Id == gives, $"{card.Key} ends with {card.Steps[^1]}, not with {recipe.Graph.Nodes.Where(n => n.Kind == parts[0]).ToList().FindIndex(n => n.Id == gives) + 1}.");
        }
    }

    /// <summary>The plan's exit: a card field sets a count. The same card with another number shows another picture.</summary>
    [AvaloniaFact]
    public void The_cards_about_counting_each_show_as_many_as_their_field_says()
    {
        var project = new ExampleGame(ShippedProjects.RecipeCards()).Project;
        var numbers = AllCards.List.Single(c => c.Key == BuiltInRecipes.Count).Numbers;
        var cards = project.Cards.Values.Where(c => c.Get(Deck.Number) is NumberValue).ToList();
        Assert.Equal(numbers.Select(n => (decimal)n), cards.Select(c => ((NumberValue)c.Get(Deck.Number)!).Number));

        var front = project.Templates.Values.Single(t => t.Name == Hammock.App.ViewModels.NodeText.Recipe(BuiltInRecipes.Count));
        var counted = Assert.Single(front.Looks, l => l.Graph.Nodes.Any(n => n.Kind == "card.field"));
        foreach (var (card, number) in cards.Zip(numbers))
        {
            var result = LookEngine.Evaluate(counted.Graph, new LookContext(card, project.Schema, v => v.ToString()!));
            Assert.Empty(result.Problems);
            var stars = Assert.IsType<ShapeFillEffect>(Assert.IsType<BlendEffect>(result.Effect).Above);
            Assert.Equal(number, Assert.IsType<CirclePoints>(Assert.IsType<CopiesShape>(stars.Shape).Points).Count);
        }
    }

    [AvaloniaFact]
    public async Task Help_opens_a_copy_each_time_that_prints_without_a_problem()
    {
        await _vm.ShowRecipeCardsCommand.ExecuteAsync(null);

        var project = _vm.Project!;
        Assert.Equal(_temp.Sub(Path.Combine("Hammock", Strings.RecipeCards_Name)), project.Session.Path);
        Assert.True(_vm.IsDesignMode);
        Assert.Contains(project.Session.Path, _vm.Message, StringComparison.Ordinal);
        Assert.True(_vm.MessageIsNews);
        var count = AllCards.List.Sum(c => Math.Max(1, c.Numbers.Count));
        Assert.Equal(count, project.Document.Current.Cards.Count);
        foreach (var setup in project.Document.Current.PrintSetups)
        {
            using var pages = new PrintPages(project, setup);
            Assert.Equal(count, pages.CardCount);
            Assert.Empty(pages.Imposed.Problems);
            var found = await Preflight.RunAsync(project, pages, cancel: TestContext.Current.CancellationToken);
            Assert.True(found.Count == 0, string.Join("\n", found.Select(f => $"{f.Kind} {f.Name} on card {f.Card?.Id} {(f.Back ? "back" : "front")}: {f.Ppi} {f.Ink} {f.Time}")));
        }

        await _vm.ShowRecipeCardsCommand.ExecuteAsync(null);
        Assert.NotEqual(project.Session.Path, _vm.Project!.Session.Path);
    }

    // The same nodes with the same settings, wired the same way, whatever their identities.
    private static bool Same(LookGraph a, LookGraph b)
    {
        static IEnumerable<(string, string)> Settings(LookNode n) => n.Settings.Select(s => (s.Name, s.Value.ToString()!));
        static IEnumerable<(int, string, int, string)> Wires(LookGraph g)
        {
            var place = g.Nodes.Select((n, i) => (n.Id, i)).ToDictionary(n => n.Id, n => n.i);
            return g.Links.Select(l => (place[l.From], l.Output, place[l.To], l.Input));
        }

        return a.Nodes.Select(n => n.Kind).SequenceEqual(b.Nodes.Select(n => n.Kind))
            && a.Nodes.Zip(b.Nodes).All(p => Settings(p.First).SequenceEqual(Settings(p.Second)))
            && Wires(a).SequenceEqual(Wires(b));
    }
}
