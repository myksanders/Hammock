using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The Finish panel, View > Finish and finishes in variant rules (ADR 0062).</summary>
public sealed class FinishPanelTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task The_panels_buttons_finish_the_selected_layers_each_as_one_undo_step()
    {
        var (window, vm, _) = await OpenAsync();
        var design = vm.Project!.Design;
        var (one, two) = (Rectangle(design, 20), Rectangle(design, 60));
        Assert.True(design.Finish.HasLayers);
        Assert.False(design.Finish.ShowsStock); // nothing is foil yet, so which foil doesn't matter

        Click(window, "FoilButton");
        Assert.Equal(LayerFinish.Foil, Layer(design, two).Finish);
        Assert.True(design.Finish.IsFoil);
        Assert.True(design.Finish.ShowsStock);

        // Two layers, one of them foil: not all of them are, so the button makes them all.
        design.Session!.Select([one, two]);
        Dispatcher.UIThread.RunJobs();
        Assert.False(design.Finish.IsFoil);
        Click(window, "RaisedButton");
        Click(window, "FoilButton");
        Assert.Equal(LayerFinish.Foil | LayerFinish.Raised, Layer(design, one).Finish);
        Assert.Equal(LayerFinish.Foil | LayerFinish.Raised, Layer(design, two).Finish);

        vm.Project.Document.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LayerFinish.Raised, Layer(design, one).Finish);
        Assert.False(design.Finish.IsFoil);
        Assert.True(design.Finish.IsRaised);

        design.Finish.LetsThrough = true;
        Assert.True(Layer(design, one).LetsFinishesThrough);
        vm.Project.Document.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.False(design.Finish.LetsThrough);

        design.Session.Select([]);
        Dispatcher.UIThread.RunJobs();
        Assert.False(design.Finish.HasLayers);
        Assert.Equal(Strings.Finish_NoSelection, design.Finish.Hint);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_projects_foil_is_chosen_once_for_every_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var finish = project.Design.Finish;
        Rectangle(project.Design, 20);
        finish.ToggleFoilCommand.Execute(null);
        Assert.Equal((int)FoilKind.Silver, finish.Foil);

        finish.Foil = (int)FoilKind.Holographic;
        Assert.True(finish.IsHolographic);
        finish.Pattern = (int)FoilPattern.Cracked;
        finish.Height = "0.8";
        finish.CommitHeight();
        Assert.Equal(new ProjectFinishes(FoilKind.Holographic, ProjectFinishes.Default.FoilColour, FoilPattern.Cracked, Length.Millimetre(0.8m)), project.Document.Current.Finishes);

        // No height, or words, are put back; too much is the most there is.
        finish.Height = "tall";
        finish.CommitHeight();
        Assert.Equal("0.8 mm", finish.Height);
        finish.Height = "12";
        finish.CommitHeight();
        Assert.Equal(ProjectFinishes.MaxHeight, project.Document.Current.Finishes.Height);

        finish.Foil = (int)FoilKind.Coloured;
        dialogs.Colour = picker =>
        {
            picker.Choose(new RgbColour(10, 120, 60));
            return true;
        };
        await finish.PickFoilColourCommand.ExecuteAsync(null);
        Assert.Equal(new RgbColour(10, 120, 60), project.Document.Current.Finishes.FoilColour);

        for (var i = 0; i < 6; i++)
        {
            project.Document.Undo();
        }

        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ProjectFinishes.Default, project.Document.Current.Finishes);
        Assert.Equal((int)FoilKind.Silver, finish.Foil);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_look_that_makes_foil_is_named_in_the_panel()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        var box = Rectangle(project.Design, 20);
        Assert.Null(project.Design.Finish.LookNote);

        var look = Services.Editing.LookCommands.Starting();
        look = look.Connect(new LookLink(look.Nodes[0].Id, "Picture", look.Nodes[1].Id, "Foil"));
        project.Session.Templates.Apply("AddLook", project.Design.Session!.TemplateId, t => t.SetLook(box, look));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Wording.Format(Strings.Finish_LookDecides, Strings.Finish_Foil), project.Design.Finish.LookNote);
        Assert.True(project.Design.Finish.ShowsStock);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task View_finish_shows_one_finish_alone_and_says_so()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        Rectangle(project.Design, 20);
        project.Design.Finish.ToggleFoilCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(FinishView.All, project.Design.Sources.Finishes);
        Assert.Null(project.FinishLabel);
        Assert.Equal(5, project.FinishChoices.Count);
        Assert.True(project.FinishChoices.Single(c => c.View == FinishView.All).IsChecked);

        project.FinishChoices.Single(c => c.View == FinishView.Foil).Choose.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(FinishView.Foil, project.Design.Sources.Finishes);
        Assert.Equal(Strings.Finish_ShowingFoil, project.FinishLabel);
        Assert.True(window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FinishLabel").IsVisible);
        Assert.Equal([FinishView.Foil], project.FinishChoices.Where(c => c.IsChecked).Select(c => c.View));

        project.ShowFinish(FinishView.InkOnly);
        Assert.Null(project.FinishLabel);
        Assert.Equal(FinishView.InkOnly, project.Prepare(project.Design.Drawing!).Finishes);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_rule_gives_some_cards_foil()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = vm.Project!.Design;
        var box = Rectangle(design, 20);
        dialogs.RulesEditor = rules =>
        {
            rules.AddRuleCommand.Execute(null);
            rules.AddChangeCommand.Execute(null);
            var change = rules.Changes[0];
            change.Kind = change.Kinds.Single(k => k.Kind == ChangeKind.Finish);
            change = rules.Changes[0];
            Assert.True(change.SetsFinish);
            Assert.Equal(Strings.Finish_None, change.Finishes[change.Finish]);
            change.Finish = change.Finishes.ToList().IndexOf($"{Strings.Finish_Foil} + {Strings.Finish_Raised}");
            Assert.True(rules.Changes[0].Finish > 0);
            return Task.CompletedTask;
        };

        await design.ShowRulesCommand.ExecuteAsync(null);

        var rule = Assert.Single(design.Session!.Template.Rules);
        Assert.Equal(new SetFinish(box, LayerFinish.Foil | LayerFinish.Raised), Assert.Single(rule.Changes));
        await CloseAsync(window);
    }

    private static Layer Layer(DesignViewModel design, LayerId id) => design.Session!.Template.FindLayer(id)!;

    private static void Click(MainWindow window, string button)
    {
        var found = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == button);
        Assert.True(found.IsEffectivelyVisible);
        found.Command!.Execute(found.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static LayerId Rectangle(DesignViewModel design, double y)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(20, y), default, 1);
        design.Session.DragTo(new PointD(80, y + 30), default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        return design.Session.Selection.Single();
    }

    private async Task<(MainWindow Window, MainWindowViewModel Model, FakeDialogs Dialogs)> OpenAsync()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 2));
        vm.Mode = 1;
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
