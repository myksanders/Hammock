using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Print.Imposition;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The Card size window, from Design and from Cards (ADR 0065), on the example game.</summary>
public sealed class CardSizeTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    private async Task<(MainWindow Window, ProjectViewModel Project)> OpenAsync()
    {
        await using (new ExampleGame(ShippedProjects.Example()).Create(_temp.Sub("game"), "game"))
        {
        }

        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(_temp.Sub("recent.json")), projects: _temp.Sub("projects"));
        await vm.OpenAsync(_temp.Sub("game"));
        var window = new MainWindow { DataContext = vm, Width = 1500, Height = 950 };
        window.Show();
        return (window, vm.Project!);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        window.Close();
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
    }

    private static CardSizeChoice Named(PhysicalSize size) => SizePickerViewModel.Choices.Single(c => c.Size == size);

    private static List<PhysicalSize> Sizes(ProjectViewModel project) =>
        [.. project.Document.Current.Cards.Values.Select(c => CardEvaluator.Evaluate(project.Document.Current, c, ProjectViewModel.ArtNames)!.Size).Distinct()];

    [AvaloniaFact]
    public async Task Another_size_from_Design_changes_every_card_and_what_prints()
    {
        var (window, project) = await OpenAsync();
        Assert.Equal("63 mm × 88 mm", project.Design.CardSize);
        var before = Texts(project);
        _dialogs.CardSize = async size =>
        {
            Assert.False(size.CanChange);
            size.Size.Choice = Named(PhysicalSize.Cards.Tarot);
            Assert.Equal(("70 mm", "120 mm"), (size.Size.Width, size.Size.Height));
            await size.Pictures;
            Assert.NotNull(size.Before.Picture);
            Assert.All(size.Designs, d => Assert.True(d.Picture is not null && d.Height > size.Before.Height));
            return size.CanChange;
        };

        await project.Design.ChangeCardSizeCommand.ExecuteAsync(null);

        Assert.Equal("70 mm × 120 mm", project.Design.CardSize);
        Assert.Equal([PhysicalSize.Cards.Tarot, PhysicalSize.Cards.Tarot.Rotated], Sizes(project).OrderBy(s => s.Width));
        PrintsAt(project, PhysicalSize.Cards.Tarot);

        _dialogs.CardSize = size =>
        {
            size.Size.Choice = Named(PhysicalSize.Cards.Poker);
            return Task.FromResult(true);
        };
        await project.Design.ChangeCardSizeCommand.ExecuteAsync(null);
        Assert.Equal([PhysicalSize.Cards.Poker, PhysicalSize.Cards.Poker.Rotated], Sizes(project).OrderBy(s => s.Width));
        Assert.Equal(before, Texts(project));
        PrintsAt(project, PhysicalSize.Cards.Poker);
        await CloseAsync(window);
    }

    // Every card is on a sheet of each of Hammock's own setups, at the size it should be cut to, either way up.
    private static void PrintsAt(ProjectViewModel project, PhysicalSize size)
    {
        foreach (var setup in PrintSetup.Starting)
        {
            using var pages = new PrintPages(project, setup);
            Assert.Empty(pages.Imposed.Problems);
            var slots = pages.Imposed.Sheets.Where(s => s.Side == SheetSide.Front).SelectMany(s => s.Slots).ToList();
            Assert.Equal(project.Document.Current.Cards.Count, slots.Select(s => s.Card).Distinct().Count());
            Assert.All(slots, s =>
            {
                Assert.Equal(size.Width.Points, Math.Min(s.Trim.Width.Points, s.Trim.Height.Points), 0.01);
                Assert.Equal(size.Height.Points, Math.Max(s.Trim.Width.Points, s.Trim.Height.Points), 0.01);
            });
            if (setup.Paper is null)
            {
                Assert.All(pages.Imposed.Sheets, s => Assert.Contains(s.Size, (PhysicalSize[])[Bled(size), Bled(size).Rotated]));
            }
        }
    }

    // Each text's size and place on every template, in whole points.
    private static List<string> Texts(ProjectViewModel project) =>
        [.. project.Document.Current.Templates.Values.OrderBy(t => t.Name, StringComparer.Ordinal).SelectMany(t => t.AllLayers().OfType<TextLayer>().Select(l =>
        {
            var box = LayerGeometry.CardBounds(t, l.Id);
            return $"{t.Name} {l.Name} {l.Paragraphs[0].Style.Size.Points:0} {box.X:0} {box.Y:0}";
        }))];

    private static PhysicalSize Bled(PhysicalSize size) => new(size.Width + Length.Millimetre(6), size.Height + Length.Millimetre(6));

    [AvaloniaFact]
    public async Task Only_one_templates_cards_can_get_a_size_which_the_list_then_shows()
    {
        var (window, project) = await OpenAsync();
        var design = project.Design;
        design.SelectedTemplate = design.Templates.First(t => t.IsUsed && !t.IsSetTemplate);
        var open = design.SelectedTemplate.Id;
        _dialogs.CardSize = size =>
        {
            Assert.True(size.HasScope && size.WholeSet);
            size.OnlyTemplate = true;
            size.Size.Choice = Named(PhysicalSize.Cards.Jumbo);
            return Task.FromResult(true);
        };

        await design.ChangeCardSizeCommand.ExecuteAsync(null);

        Assert.Equal(open, design.SelectedTemplate!.Id);
        Assert.Contains("127 mm", design.SelectedTemplate.Use, StringComparison.Ordinal);
        Assert.Equal(PhysicalSize.Cards.Poker, project.Document.Current.Sets[0].CardSize);
        Assert.Contains(PhysicalSize.Cards.Poker, Sizes(project));

        // Next time it is that template's own size that is offered, and changing the whole set says it stays.
        _dialogs.CardSize = size =>
        {
            Assert.True(size.OnlyTemplate);
            Assert.Equal("127 mm", size.Size.Width);
            size.WholeSet = true;
            Assert.Equal("63 mm", size.Size.Width);
            size.Size.Choice = Named(PhysicalSize.Cards.Square);
            Assert.Contains(size.Notes, n => n.Contains(design.SelectedTemplate.Name, StringComparison.Ordinal));
            return Task.FromResult(false);
        };
        await design.ChangeCardSizeCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_shared_template_is_copied_and_Design_opens_the_copy()
    {
        var (window, project) = await OpenAsync();
        var used = project.Document.Current.Sets[0].Template!.Value;
        project.Session.Templates.UseTemplate(project.Session.Commands.AddSet("Expansion"), used);
        project.Design.SelectedTemplate = project.Design.Templates.Single(t => t.Id == used);
        _dialogs.CardSize = size =>
        {
            size.Size.Choice = Named(PhysicalSize.Cards.Tarot);
            Assert.Contains(size.Notes, n => n.Contains("own copy", StringComparison.Ordinal));
            return Task.FromResult(true);
        };

        await project.Design.ChangeCardSizeCommand.ExecuteAsync(null);

        Assert.NotEqual(used, project.Design.SelectedTemplate!.Id);
        Assert.Equal("70 mm × 120 mm", project.Design.CardSize);
        Assert.Equal(PhysicalSize.Cards.Poker, project.Document.Current.Templates[used].Size);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_set_menu_in_Cards_changes_its_cards_too()
    {
        var (window, project) = await OpenAsync();
        _dialogs.CardSize = size =>
        {
            Assert.False(size.HasScope);
            (size.Size.Width, size.Size.Height) = ("2.5in", "3.5in");
            Assert.Equal(PhysicalSize.Cards.UsPoker, size.Size.Choice.Size);
            size.Chosen = size.Designs[1];
            return Task.FromResult(true);
        };

        await project.ChangeCardSizeCommand.ExecuteAsync(null);

        Assert.Equal([PhysicalSize.Cards.UsPoker, PhysicalSize.Cards.UsPoker.Rotated], Sizes(project).OrderBy(s => s.Width));
        await CloseAsync(window);
    }

    [Theory]
    [InlineData("", "88")]
    [InlineData("9 mm", "88")]
    [InlineData("63", "2 m")]
    [InlineData("500", "88")]
    public void A_size_that_isnt_one_is_said_to_be_wrong(string width, string height)
    {
        var changes = 0;
        var picker = new SizePickerViewModel(PhysicalSize.Cards.Poker, () => changes++);
        Assert.Null(picker.Problem);

        (picker.Width, picker.Height) = (width, height);

        Assert.Null(picker.Size);
        Assert.NotNull(picker.Problem);
        Assert.Equal(Strings.Size_Custom, picker.Choice.Label);
        picker.Choice = Named(PhysicalSize.Cards.Square);
        Assert.Equal(PhysicalSize.Cards.Square, picker.Size);
        Assert.True(changes >= 2);
    }

    [AvaloniaFact]
    public async Task The_window_shows_the_card_now_and_both_ways_at_one_measure()
    {
        var (window, project) = await OpenAsync();
        _dialogs.CardSize = async size =>
        {
            size.Size.Choice = Named(PhysicalSize.Cards.Tarot);
            await size.Pictures;
            var shown = new CardSizeWindow { DataContext = size };
            shown.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, shown.GetVisualDescendants().OfType<ListBoxItem>().Count());
            Assert.Equal(70.0 / 63, size.Designs[0].Width / size.Before.Width, 0.001);
            shown.Close();
            return false;
        };
        await project.Design.ChangeCardSizeCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }
}
