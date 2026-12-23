using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The node panel under the design canvas (Phase 5 step 2).</summary>
public sealed class NodeEditorTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Every_node_kind_port_choice_family_problem_and_built_in_effect_has_its_own_words()
    {
        var missing = new List<string>();
        void Check(string key)
        {
            if (NodeText.Find(key) is null)
            {
                missing.Add(key);
            }
        }

        foreach (var kind in NodeCatalogue.All)
        {
            Check("Node_" + NodeText.Key(kind.Kind));
            Check("NodeFamily_" + NodeText.Key(NodeText.FamilyKey(kind.Kind)));
            foreach (var port in kind.Inputs.Concat(kind.Outputs))
            {
                Check("NodePort_" + NodeText.Key(port.Name));
            }

            foreach (var option in kind.Options)
            {
                Check("NodePort_" + NodeText.Key(option.Name));
                foreach (var choice in option.Choices)
                {
                    Check("NodeChoice_" + NodeText.Key(choice));
                }
            }
        }

        foreach (var problem in Enum.GetValues<LookProblemKind>())
        {
            Check("NodeProblem_" + problem);
        }

        foreach (var type in Enum.GetValues<PortType>())
        {
            Check("NodeType_" + type);
        }

        foreach (var recipe in BuiltInRecipes.All)
        {
            Check("Recipe_" + NodeText.Key(recipe.Key));
            foreach (var port in recipe.Recipe.Graph.Ports)
            {
                Check("NodePort_" + NodeText.Key(port.Name));
            }
        }

        Assert.Equal("", string.Join(", ", missing.Distinct()));
    }

    [AvaloniaFact]
    public async Task The_panel_asks_for_one_layer_and_offers_to_start_its_look()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var nodes = design.Nodes;

        Assert.Equal(Strings.Nodes_SelectALayer, nodes.Message);
        Assert.False(nodes.CanAddLook);

        DrawRectangle(design, 10, 10, 60, 40);
        Assert.False(nodes.HasGraph);
        Assert.True(nodes.CanAddLook);
        Assert.Contains(design.Layers[0].Name, nodes.Message, StringComparison.Ordinal);

        nodes.AddLookCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(nodes.HasGraph);
        Assert.Null(nodes.Message);
        Assert.Equal([NodeCatalogue.LayerIn, NodeCatalogue.LookOut], nodes.Graph!.Nodes.Select(n => n.Kind));
        Assert.Single(nodes.Graph.Links);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Nodes_are_added_wired_set_and_undone_and_the_wire_shows_its_value()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);

        nodes.AddNode("value.math", new Point(0, 200));
        var math = Assert.Single(nodes.Selected);
        nodes.AddNode("picture.opacity", new Point(200, 200));
        var opacity = Assert.Single(nodes.Selected);

        Assert.False(nodes.Fits(math, "Result", opacity, "Picture"));
        Assert.True(nodes.Connect(math, "Result", opacity, "Opacity"));

        nodes.Select([math]);
        var a = Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "A"));
        a.Text = "40";
        Dispatcher.UIThread.RunJobs();

        var link = nodes.Graph!.LinkInto(opacity, "Opacity")!;
        Assert.Equal("40", nodes.WireText[link]);

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("0", nodes.WireText[nodes.Graph!.LinkInto(opacity, "Opacity")!]);

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(nodes.Graph!.LinkInto(opacity, "Opacity"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_light_node_using_the_project_light_moves_it_for_every_light_and_undoes_in_one_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);

        nodes.AddNode("picture.light", new Point(0, 200));
        var angle = Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Angle"));
        Assert.Equal(Strings.Nodes_ProjectLightTip, angle.Tip);
        Assert.Equal("120", angle.Text);

        angle.Text = "45";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new GlobalLight(45, 30), vm.Project!.Document.Current.Light);
        Assert.Equal("45", Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Angle")).Text);

        // Told to use its own light, the node's rows are its own again and the project's light stays.
        var own = Assert.IsType<YesNoSettingRow>(nodes.Settings.Single(r => r.Name == "Project light"));
        own.IsOn = false;
        Dispatcher.UIThread.RunJobs();
        var ownAngle = Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Angle"));
        Assert.Null(ownAngle.Tip);
        ownAngle.Text = "200";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new GlobalLight(45, 30), vm.Project!.Document.Current.Light);

        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(GlobalLight.Default, vm.Project!.Document.Current.Light);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_built_in_effect_shows_its_settings_on_the_group_and_its_angle_moves_the_project_light()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);

        nodes.Add(nodes.Choices.Single(c => c.BuiltIn?.Graph == BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.DropShadow).Recipe.Graph), new Point(0, 200));
        Assert.Equal(["Picture", "Colour", "Opacity", "Angle", "Project light", "Distance", "Spread", "Size"], nodes.Settings.Select(r => r.Name));
        Assert.Equal("75", Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Opacity")).Text);
        var angle = Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Angle"));
        Assert.Equal(Strings.Nodes_ProjectLightTip, angle.Tip);

        angle.Text = "90";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new GlobalLight(90, 30), vm.Project!.Document.Current.Light);

        Assert.IsType<YesNoSettingRow>(nodes.Settings.Single(r => r.Name == "Project light")).IsOn = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == "Angle")).Tip);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_group_opens_shows_its_crumbs_and_closes_when_its_making_is_undone()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(0, 200));
        nodes.AddNode("picture.offset", new Point(200, 200));
        nodes.Select(nodes.Graph!.Nodes.Where(n => n.Kind is "picture.blur" or "picture.offset").Select(n => n.Id));

        nodes.GroupSelectedCommand.Execute(null);
        var group = Assert.Single(nodes.Selected);
        nodes.OpenGroupCommand.Execute(null);

        Assert.True(nodes.IsInGroup);
        Assert.Equal(2, nodes.Crumbs.Count);
        Assert.Equal(Strings.Nodes_NewGroupName, nodes.Crumbs[1].Name);
        Assert.Contains(nodes.Graph!.Nodes, n => n.Kind == "picture.blur");

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(nodes.IsInGroup);
        Assert.Null(nodes.Graph!.Find(group));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Moving_nodes_is_one_undo_and_escape_puts_them_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(0, 200));
        var blur = Assert.Single(nodes.Selected);
        var start = nodes.Graph!.Find(blur)!.Position;

        nodes.BeginMove();
        nodes.ShowMove(10, 0);
        nodes.ShowMove(30, 20);
        nodes.FinishMove();
        Assert.Equal(new PanelPoint(start.X + 30, start.Y + 20), nodes.Graph!.Find(blur)!.Position);

        nodes.BeginMove();
        nodes.ShowMove(500, 500);
        nodes.CancelMove();
        Assert.Equal(new PanelPoint(start.X + 30, start.Y + 20), nodes.Graph!.Find(blur)!.Position);

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(start, nodes.Graph!.Find(blur)!.Position);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Add_node_search_lists_kinds_by_name_or_family()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);

        nodes.StartAdding();
        Assert.Equal(nodes.Choices.Count, nodes.ShownChoices.Count);

        nodes.Search = Strings.Node_picture_blur;
        Assert.Equal("picture.blur", Assert.Single(nodes.ShownChoices).Kind);
        Assert.Same(nodes.ShownChoices[0], nodes.Chosen);

        nodes.Search = "zzzz";
        Assert.Empty(nodes.ShownChoices);
        Assert.True(nodes.NothingMatches);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Keys_in_the_node_panel_act_on_nodes_not_on_the_canvas()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        var design = vm.Project!.Design;
        nodes.AddNode("picture.blur", new Point(0, 200));
        var blur = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();

        var graph = window.GetVisualDescendants().OfType<NodeGraph>().Single();
        Assert.True(graph.IsEffectivelyVisible);
        graph.Focus();
        window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.True(nodes.Graph!.Find(blur)!.Muted);
        Assert.True(design.IsSelectTool);

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(nodes.Graph!.Find(blur));
        Assert.Single(design.Layers);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_node_editor_shows_and_hides_from_the_view_menu_and_is_remembered()
    {
        var (window, vm, _) = await OpenAsync();
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var panel = window.GetVisualDescendants().OfType<NodeEditorView>().Single();
        var menu = window.FindControl<MenuItem>("NodeEditorMenu")!;
        Assert.False(panel.IsVisible);
        Assert.False(menu.IsChecked);

        menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(panel.IsVisible);
        Assert.True(menu.IsChecked);
        Assert.True(vm.Preferences.Current.ShowNodeEditor);

        menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.False(panel.IsVisible);
        Assert.False(menu.IsChecked);
        Assert.False(vm.Preferences.Current.ShowNodeEditor);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_node_panel_fills_the_room_its_splitter_gives_it_and_gives_it_back_when_hidden()
    {
        var (window, vm, _) = await OpenAsync();
        vm.Mode = 1;
        vm.ShowNodeEditor = true;
        Dispatcher.UIThread.RunJobs();
        var panel = window.GetVisualDescendants().OfType<NodeEditorView>().Single();
        var column = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CanvasColumn");
        var canvas = column.Children.Single(c => Grid.GetRow(c) == 0);
        var row = column.RowDefinitions[2];
        Assert.Equal(300, panel.Bounds.Height, 0.5);

        // What the splitter does: it sets the row's height.
        row.Height = new GridLength(420);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(420, panel.Bounds.Height, 0.5);
        Assert.Equal(column.Bounds.Height, canvas.Bounds.Height + 6 + panel.Bounds.Height, 0.5);

        vm.ShowNodeEditor = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(column.Bounds.Height, canvas.Bounds.Height, 0.5);

        vm.ShowNodeEditor = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(420, panel.Bounds.Height, 0.5);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Edit_look_in_the_layer_menu_opens_the_node_panel()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Assert.False(design.EditLookCommand.CanExecute(null));
        DrawRectangle(design, 10, 10, 60, 40);

        design.EditLookCommand.Execute(null);

        Assert.True(vm.ShowNodeEditor);
        Assert.True(design.Nodes.CanAddLook);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_saved_recipe_shows_in_add_node_and_adds_as_a_group()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(0, 200));
        nodes.AddNode("picture.offset", new Point(200, 200));
        nodes.Select(nodes.Graph!.Nodes.Where(n => n.Kind is "picture.blur" or "picture.offset").Select(n => n.Id));

        dialogs.Prompts.Enqueue("Soft drop");
        await nodes.SaveRecipeCommand.ExecuteAsync(null);

        Assert.Equal("Soft drop", Assert.Single(vm.Recipes.List()).Recipe.Name);
        nodes.StartAdding();
        nodes.Search = "soft";
        var choice = Assert.Single(nodes.ShownChoices);
        Assert.True(choice.IsRecipe);
        Assert.Equal(Strings.NodeFamily_Recipes, choice.Family);

        nodes.Add(choice, new Point(0, 400));

        var group = nodes.Graph!.Find(Assert.Single(nodes.Selected))!;
        Assert.Equal("Soft drop", group.Label);
        Assert.Equal(2, group.Inner!.Nodes.Count(n => n.Kind is "picture.blur" or "picture.offset"));
        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(nodes.Graph!.Find(group.Id));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_recipe_shared_as_a_file_is_brought_in_and_added_to_the_look()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(0, 200));
        var file = _temp.Sub("shared" + Services.Looks.RecipeLibrary.Extension);

        dialogs.Prompts.Enqueue("Haze");
        dialogs.Files.Enqueue(file);
        await nodes.ExportRecipeCommand.ExecuteAsync(null);
        Assert.True(File.Exists(file));
        Assert.Empty(vm.Recipes.List());

        dialogs.Files.Enqueue(file);
        await nodes.ImportRecipeCommand.ExecuteAsync(null);
        Assert.Equal("Haze", Assert.Single(vm.Recipes.List()).Recipe.Name);
        Assert.Equal("Haze", nodes.Graph!.Find(Assert.Single(nodes.Selected))!.Label);

        // The same again: kept beside the first under a numbered name.
        dialogs.Files.Enqueue(file);
        dialogs.Choices.Enqueue(1);
        await nodes.ImportRecipeCommand.ExecuteAsync(null);
        Assert.Equal(["Haze", "Haze 2"], vm.Recipes.List().Select(r => r.Recipe.Name));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_file_that_is_not_a_recipe_is_refused_with_a_message()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var file = _temp.Sub("notes" + Services.Looks.RecipeLibrary.Extension);
        await File.WriteAllTextAsync(file, "shopping list");

        dialogs.Files.Enqueue(file);
        await nodes.ImportRecipeCommand.ExecuteAsync(null);

        Assert.Empty(vm.Recipes.List());
        Assert.Equal(Wording.Format(Strings.Recipes_CantRead, Path.GetFileName(file)), vm.Message);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_built_in_drop_shadow_draws_on_the_card_and_its_wires_show_pictures()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var design = vm.Project!.Design;
        nodes.StartAdding();
        nodes.Search = Strings.Recipe_drop_shadow;
        var choice = nodes.ShownChoices.Single(c => c.Title == Strings.Recipe_drop_shadow);
        Assert.Equal(Strings.NodeFamily_Effects, choice.Family);
        Assert.False(choice.IsRecipe); // it comes with Hammock: nothing to remove

        nodes.Add(choice, new Point(200, 0));
        var shadow = Assert.Single(nodes.Selected);
        var (input, output) = (nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn), nodes.Graph.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut));
        Assert.True(nodes.Connect(input.Id, "Picture", shadow, "Picture"));
        Assert.True(nodes.Connect(shadow, "Picture", output.Id, "Look"));
        Dispatcher.UIThread.RunJobs();

        var looked = Assert.IsType<EffectOp>(design.Drawing!.Ops.Single(op => op is EffectOp));
        var parts = EffectParts.Of(looked.Effect);
        Assert.True(parts.Layer);
        Assert.IsType<FillEffect>(Assert.Single(parts.Under));
        Assert.Equal(2, nodes.WirePictures.Count);
        Assert.All(nodes.WirePictures.Values, p => Assert.True(p.PixelSize.Width is > 0 and <= 96));
        await CloseAsync(window);
    }

    private static void DrawRectangle(DesignViewModel design, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        var session = design.Session!;
        session.Press(new PointD(x1, y1), default, 1);
        session.DragTo(new PointD(x2, y2), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<DesignViewModel> WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        return vm.Project.Design;
    }

    private static async Task<NodeEditorViewModel> WithLookAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 60, 40);
        design.Nodes.AddLookCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return design.Nodes;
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
