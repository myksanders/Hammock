using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Step 8: layers taking their properties from fields, and the variant rules editor.</summary>
public sealed class BindingsAndRulesTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task A_fill_bound_to_a_choice_field_takes_the_swatch_of_that_name()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var spell = Swatch.Create("Spell", new CmykColour(0, 100, 100, 0));
        vm.Project!.Document.Edit("Swatch", t => t.AddSwatch(spell));
        Dispatcher.UIThread.RunJobs();

        dialogs.Colour = picker =>
        {
            picker.ByField = true;
            picker.ChosenField = picker.FieldChoices.Single(f => f.Label == "Type");
            return true;
        };
        await design.Appearance.PickFillCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var template = vm.Project.Document.Current.Templates[design.Session!.TemplateId];
        Assert.Equal(new Binding(design.Session.Selection[0], BoundProperty.Fill, Field(vm, "Type")), Assert.Single(template.Bindings));
        var fill = design.Appearance.FillNote;
        Assert.Equal(Wording.Format(Strings.Data_From, "Type"), fill.Label);

        // Card 1 is a spell: the swatch called Spell fills it. Card 0 is a unit, and no swatch is called Unit.
        design.PreviewCard = design.PreviewCards.Single(p => p.Label == "Card 1");
        Assert.Equal(new SolidPaint(spell.Colour), Assert.IsType<ShapeOp>(design.Drawing!.Ops[0]).Fill);
        Assert.False(fill.HasNote);

        design.PreviewCard = design.PreviewCards.Single(p => p.Label == "Card 0");
        Assert.True(fill.IsProblem);
        Assert.Equal(Wording.Format(Strings.Data_NotAColour, "Unit"), fill.Note);

        fill.UnbindCommand.Execute(null);
        Assert.True(vm.Project.Document.Current.Templates[design.Session.TemplateId].Bindings.IsEmpty);
        Assert.False(fill.IsBound);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Colour_by_field_offers_only_the_fields_that_can_name_a_colour_and_shows_what_each_value_gives()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var spell = Swatch.Create("Spell", new CmykColour(0, 100, 100, 0));
        vm.Project!.Document.Edit("Swatch", t => t.AddSwatch(spell));
        ColourPickerViewModel? seen = null;
        dialogs.Colour = picker =>
        {
            seen = picker;
            picker.ByField = true;
            picker.ChosenField = picker.FieldChoices.Single(f => f.Label == "Type");
            return false;
        };

        await design.Appearance.PickFillCommand.ExecuteAsync(null);

        Assert.Equal(["Name", "Type"], seen!.FieldChoices.Select(f => f.Label));
        var spells = seen.FieldValues.Single(v => v.Value == "Spell");
        Assert.NotNull(spells.Chip);
        Assert.False(spells.IsProblem);
        Assert.True(seen.FieldValues.Single(v => v.Value == "Unit").IsProblem);
        Assert.True(vm.Project.Document.Current.Templates[design.Session!.TemplateId].Bindings.IsEmpty);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_rule_made_in_the_editor_changes_the_cards_it_matches_and_lists_them()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var layer = design.Session!.Selection[0];
        dialogs.RulesEditor = rules =>
        {
            rules.AddRuleCommand.Execute(null);
            rules.AddConditionCommand.Execute(null);
            var clause = Assert.Single(rules.Clauses);
            clause.ChosenField = clause.Fields.Single(f => f.Label == "Type");
            clause = Assert.Single(rules.Clauses);
            clause.Test = clause.Tests.Single(t => t.Test == Test.Is);
            Assert.True(clause.PicksValue);
            clause.Value = "Spell";

            rules.AddChangeCommand.Execute(null);
            var change = Assert.Single(rules.Changes);
            Assert.Equal(layer, change.Layer!.Id);
            Assert.Equal(ChangeKind.Hide, change.Kind!.Kind);

            Assert.Equal(Wording.Format(Strings.Rules_MatchSummary, 1, 3), rules.MatchSummary);
            var matched = Assert.Single(rules.Matches);
            Assert.Equal("Card 1", matched.Label);
            Assert.Equal("Type is Spell", Assert.Single(rules.Rules).When);
            rules.ShowCardCommand.Execute(matched);
            return Task.CompletedTask;
        };

        await design.ShowRulesCommand.ExecuteAsync(null);

        var rule = Assert.Single(vm.Project!.Document.Current.Templates[design.Session.TemplateId].Rules);
        Assert.Equal(Condition.Where(Clause.Is(Field(vm, "Type"), new ChoiceValue("Spell"))), rule.When);
        Assert.Equal([new ShowLayer(layer, false)], rule.Changes);
        Assert.Equal("Card 1", design.PreviewCard!.Label);
        Assert.Empty(design.Drawing!.Ops); // the rectangle is hidden on a spell
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_typed_value_applies_once_it_fits_the_field_and_a_wrong_one_is_explained()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        dialogs.RulesEditor = rules =>
        {
            rules.AddRuleCommand.Execute(null);
            rules.AddConditionCommand.Execute(null);
            var clause = rules.Clauses[0];
            clause.ChosenField = clause.Fields.Single(f => f.Label == "Cost");
            clause = rules.Clauses[0];
            clause.Test = clause.Tests.Single(t => t.Test == Test.GreaterOrEqual);
            Assert.True(clause.Waiting);
            Assert.True(clause.TypesValue);

            clause.Text = "lots";
            clause.CommitText();
            Assert.Equal(Wording.Format(Strings.Rules_BadValue, "lots", "Cost"), rules.Problem);

            clause.Text = "2";
            clause.CommitText();
            Assert.Null(rules.Problem);
            Assert.Equal(Wording.Format(Strings.Rules_MatchSummary, 1, 3), rules.MatchSummary);

            rules.AddChangeCommand.Execute(null);
            var change = rules.Changes[0];
            change.Kind = change.Kinds.Single(k => k.Kind == ChangeKind.Fill);
            change = rules.Changes[0];
            change.Text = "#FF0000";
            change.CommitText();
            return Task.CompletedTask;
        };

        await design.ShowRulesCommand.ExecuteAsync(null);

        var rule = Assert.Single(vm.Project!.Document.Current.Templates[design.Session!.TemplateId].Rules);
        Assert.Equal(new Clause(Field(vm, "Cost"), Test.GreaterOrEqual, [new NumberValue(2)]), Assert.Single(rule.When.AllOf));
        Assert.Equal(new SetFill(design.Session.Selection[0], new SolidPaint(RgbColour.FromHex("#FF0000"))), Assert.Single(rule.Changes));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Rules_can_be_reordered_and_deleted_each_as_one_undo_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        dialogs.RulesEditor = rules =>
        {
            rules.AddRuleCommand.Execute(null);
            rules.AddRuleCommand.Execute(null);
            rules.AddConditionCommand.Execute(null);
            Assert.Equal(1, rules.Selected!.Index);

            rules.MoveRuleUpCommand.Execute(null);
            Assert.Equal(0, rules.Selected!.Index);
            Assert.Equal(Strings.Rules_EveryCard, rules.Rules[1].When);

            rules.DeleteRuleCommand.Execute(null);
            Assert.Single(rules.Rules);
            return Task.CompletedTask;
        };

        await design.ShowRulesCommand.ExecuteAsync(null);
        var document = vm.Project!.Document;
        Assert.Equal(Condition.Always, Assert.Single(document.Current.Templates[design.Session!.TemplateId].Rules).When);

        document.Undo();
        Assert.Equal(2, document.Current.Templates[design.Session.TemplateId].Rules.Count);
        await CloseAsync(window);
    }

    private static FieldId Field(MainWindowViewModel vm, string name) => vm.Project!.Document.Current.Schema.FindByName(name)!.Id;

    private static async Task<DesignViewModel> WithRectangleAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(60, 80), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
        design.PreviewCard = design.PreviewCards.First(p => p.Label == "Card 0");
        Assert.Single(session.Selection);
        return design;
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm, FakeDialogs Dialogs)> OpenAsync()
    {
        var path = ProjectOnDisk.Sample(_temp, cards: 3);
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(path);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
