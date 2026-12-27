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
            if (NodeText.Help(kind.Kind) == Strings.NodeHelp_Unknown)
            {
                missing.Add("NodeHelp_" + NodeText.Key(kind.Kind));
            }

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
            Check("RecipeHelp_" + NodeText.Key(recipe.Key));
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
    public async Task Shared_light_says_how_many_other_layers_move_and_unticking_keeps_the_light_where_it_is()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        void AddBevel() => nodes.Add(nodes.Choices.Single(c => c.BuiltIn?.Graph == BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.Bevel).Recipe.Graph), new Point(0, 200));
        YesNoSettingRow Shared() => Assert.IsType<YesNoSettingRow>(nodes.Settings.Single(r => r.Name == SharedLight.Port));
        NumberSettingRow Number(string name) => Assert.IsType<NumberSettingRow>(nodes.Settings.Single(r => r.Name == name));
        AddBevel();
        Assert.Equal(Strings.Nodes_SharedLightAlone, Shared().Note);

        DrawRectangle(vm.Project!.Design, 80, 60, 120, 90);
        nodes.AddLookCommand.Execute(null);
        AddBevel();
        Assert.Equal(Strings.Nodes_SharedLightOne, Shared().Note);
        Number(SharedLight.Angle).Text = "157.2";
        Number(SharedLight.Altitude).Text = "14";
        Dispatcher.UIThread.RunJobs();
        Assert.True(Number(SharedLight.Angle).IsSharedLight);

        Shared().IsOn = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Shared().Note);
        Assert.False(Number(SharedLight.Angle).IsSharedLight);
        Assert.Equal((157.2m, 14m), (decimal.Parse(Number(SharedLight.Angle).Text, Wording.Culture), decimal.Parse(Number(SharedLight.Altitude).Text, Wording.Culture)));

        Number(SharedLight.Angle).Text = "10";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new GlobalLight(157.2m, 14), vm.Project.Document.Current.Light);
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
        Assert.Equal(["picture.blur", "picture.streak-blur"], nodes.ShownChoices.Select(c => c.Kind));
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
        await PreviewsAsync(nodes);
        Assert.Equal(2, nodes.WirePictures.Count);
        Assert.All(nodes.WirePictures.Values, p => Assert.True(p.PixelSize.Width is > 0 and <= 96));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Wire_pictures_can_be_turned_off_and_that_is_remembered()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        await PreviewsAsync(nodes);
        Assert.Single(nodes.WirePictures);
        var before = nodes.WirePictures.Values.Single();

        // Something that changes neither the layer nor the wire's picture doesn't draw it again.
        nodes.AddNode("value.number", new Point(0, 300));
        await PreviewsAsync(nodes);
        Assert.Same(before, nodes.WirePictures.Values.Single());

        nodes.ShowsWirePictures = false;
        Assert.Empty(nodes.WirePictures);
        Assert.False(nodes.IsDrawingPreviews);
        Assert.False(vm.Preferences.Current.ShowWirePictures);

        nodes.ShowsWirePictures = true;
        await PreviewsAsync(nodes);
        Assert.Single(nodes.WirePictures);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_wire_let_go_over_empty_space_offers_what_fits_and_wires_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var layer = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn).Id;

        nodes.StartAdding(new WireStart(layer, "Shape", true, PortType.Shape));
        Assert.Equal("shape.fill", nodes.Chosen!.Kind);
        Assert.All(nodes.ShownChoices, c => Assert.NotNull(c.Port));
        Assert.DoesNotContain(nodes.ShownChoices, c => c.Kind == "picture.blur");
        Assert.NotNull(nodes.AddingHint);

        nodes.Add(nodes.Chosen, new Point(200, 200));
        var fill = Assert.Single(nodes.Selected);
        Assert.Equal(new LookLink(layer, "Shape", fill, "Shape"), nodes.Graph!.LinkInto(fill, "Shape"));

        // Backwards, from an input: what gives a colour.
        nodes.StartAdding(new WireStart(fill, "Colour", false, PortType.Colour));
        Assert.Contains(nodes.ShownChoices, c => c.Kind == "value.colour");
        nodes.Add(nodes.ShownChoices.First(c => c.Kind == "value.colour"), new Point(0, 300));
        Assert.Equal(Assert.Single(nodes.Selected), nodes.Graph!.LinkInto(fill, "Colour")!.From);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task With_one_node_selected_add_node_starts_with_what_usually_follows_and_puts_it_in_the_wire()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var layer = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn).Id;
        var output = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut).Id;
        nodes.Select([layer]);

        nodes.StartAdding();
        Assert.Equal(nodes.Choices.Count, nodes.ShownChoices.Count); // suggestions come first; the rest is still there
        Assert.True(nodes.Chosen!.IsSuggested);
        nodes.Search = Strings.Recipe_drop_shadow;
        nodes.Add(nodes.Chosen!, new Point(200, 0));

        var shadow = Assert.Single(nodes.Selected);
        Assert.Equal(layer, nodes.Graph!.LinkInto(shadow, "Picture")!.From);
        Assert.Equal(shadow, nodes.Graph!.LinkInto(output, "Look")!.From);

        // Another effect after that one: on the end, where the look's output moves over for it.
        nodes.StartAdding();
        nodes.Search = Strings.Recipe_bevel;
        nodes.Add(nodes.Chosen!, new Point(200, 0));
        var bevel = Assert.Single(nodes.Selected);
        Assert.Equal(shadow, nodes.Graph!.LinkInto(bevel, "Picture")!.From);
        Assert.Equal(bevel, nodes.Graph!.LinkInto(output, "Look")!.From);
        Assert.DoesNotContain(nodes.Boxes, a => nodes.Boxes.Any(b => a != b && a.Bounds.Intersects(b.Bounds)));

        nodes.Select([]);
        nodes.StartAdding();
        Assert.All(nodes.ShownChoices, c => Assert.False(c.IsSuggested));
        Assert.Null(nodes.AddingHint);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_layer_node_shows_the_layers_own_properties_and_follows_them()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var layer = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn);
        var rows = nodes.Boxes.Single(b => b.Node.Id == layer.Id).Rows.Select(r => r.Name).ToList();
        Assert.Contains(LayerValues.Fill, rows);
        Assert.Contains(LayerValues.OutlineWidth, rows);
        Assert.DoesNotContain(LayerValues.Font, rows);

        var template = vm.Project!.Design.SelectedTemplate!.Id;
        var box = vm.Project.Document.Current.Templates[template].Layers.OfType<RectangleLayer>().Single();
        var templates = new Hammock.Services.Editing.TemplateCommands(vm.Project.Document);
        var red = new RgbColour(200, 10, 10);
        templates.UpdateLayer(template, box.Id, l => (RectangleLayer)l with { Fill = new SolidPaint(red) });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(red, nodes.LayerColours[LayerValues.Fill]);

        templates.UpdateLayer(template, box.Id, l => (RectangleLayer)l with { Fill = null });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Strings.Nodes_LayerNone, nodes.LayerText[LayerValues.Fill]);

        nodes.Select([layer.Id]);
        Assert.True(nodes.IsLayerNode);
        Assert.Contains(nodes.Settings.OfType<LayerValueRow>(), r => r.Name == LayerValues.Fill && r.Text == Strings.Nodes_LayerNone);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Nodes_show_how_long_they_took_once_the_canvas_has_drawn_the_look()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        var layer = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn).Id;
        nodes.Select([layer]);
        nodes.StartAdding();
        nodes.Search = Strings.Recipe_bevel;
        nodes.Add(nodes.Chosen!, new Point(200, 0));
        var bevel = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();

        // What the canvas does each time it paints, on a surface of its own: the test platform doesn't paint pictures.
        var design = vm.Project!.Design;
        var sources = design.Sources!;
        using (var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(400, 560)))
        using (var pass = sources.Live!.Begin(this))
        {
            surface.Canvas.Scale(1.5f);
            Rendering.SkiaRenderer.Draw(surface.Canvas, design.Drawing!, sources.OnCanvas(pass));
        }

        await sources.Live.IdleAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.True(nodes.NodeTimes[bevel] > TimeSpan.Zero);
        Assert.NotNull(nodes.TimeTip(bevel));
        Assert.True(nodes.LookTime >= nodes.NodeTimes[bevel]);
        Assert.NotNull(nodes.LookTimeText);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_a_nodes_number_goes_all_the_way_in_one_undo_step_and_the_next_drag_works()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode(NodeCatalogue.Light, new Point(40, 40));
        Dispatcher.UIThread.RunJobs();
        var document = vm.Project!.Document;
        var graph = window.GetVisualDescendants().OfType<NodeGraph>().Single();
        var row = Assert.IsType<NumberSettingRow>(nodes.Settings.First(r => r is NumberSettingRow));
        var before = decimal.Parse(row.Text, Wording.Culture);
        var number = window.GetVisualDescendants().OfType<NumberBox>().Single(b => b.DataContext == row);
        number.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var undoCount = document.UndoCount;

        Drag(window, number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height / 2), window)!.Value, new Vector(0, -5));

        Assert.Equal(before + 5, decimal.Parse(Assert.IsType<NumberSettingRow>(nodes.Settings.First(r => r is NumberSettingRow)).Text, Wording.Culture));
        Assert.False(document.InGesture);
        Assert.Equal(undoCount + 1, document.UndoCount);

        // What crashed: the next drag, of a node here.
        var box = nodes.Boxes.Single(b => b.Node.Kind == NodeCatalogue.Light);
        Drag(window, graph.TranslatePoint(graph.ToScreen(new Point(box.Header.X + 20, box.Header.Center.Y)), window)!.Value, new Vector(20, 10));

        Assert.Equal(undoCount + 2, document.UndoCount);
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.Equal(before, decimal.Parse(Assert.IsType<NumberSettingRow>(nodes.Settings.First(r => r is NumberSettingRow)).Text, Wording.Culture));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_number_drag_whose_box_goes_away_midway_ends_there_and_the_canvas_still_works()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode(NodeCatalogue.Light, new Point(40, 40));
        Dispatcher.UIThread.RunJobs();
        var number = window.GetVisualDescendants().OfType<NumberBox>().First(b => b.DataContext is NumberSettingRow);
        number.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var at = number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height / 2), window)!.Value;

        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at - new Point(0, 5));
        Assert.True(vm.Project!.Document.InGesture);
        nodes.Select([]);
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.Project.Document.InGesture);
        window.MouseUp(at - new Point(0, 5), MouseButton.Left);
        var layers = vm.Project.Design.Layers.Count;
        DrawRectangle(vm.Project.Design, 20, 60, 50, 90);
        Assert.Equal(layers + 1, vm.Project.Design.Layers.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_length_typed_in_another_unit_shows_in_millimetres_once_entered()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(40, 40));
        Dispatcher.UIThread.RunJobs();
        var length = window.GetVisualDescendants().OfType<NumberBox>().First(b => b.DataContext is LengthSettingRow);

        length.Focus();
        length.Text = "0.5 in";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("12.7 mm", window.GetVisualDescendants().OfType<NumberBox>().First(b => b.DataContext is LengthSettingRow).Text);
        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual("12.7 mm", window.GetVisualDescendants().OfType<NumberBox>().First(b => b.DataContext is LengthSettingRow).Text);
        await CloseAsync(window);
    }

    private static void Drag(Window window, Point from, Vector by)
    {
        window.MouseDown(from, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        for (var i = 1; i <= 5; i++)
        {
            window.MouseMove(from + (by * i / 5));
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(from + by, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task The_question_mark_on_a_node_explains_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        Dispatcher.UIThread.RunJobs();
        var view = window.GetVisualDescendants().OfType<NodeEditorView>().Single();
        var graph = window.GetVisualDescendants().OfType<NodeGraph>().Single();
        var box = nodes.Boxes.Single(b => b.Node.Kind == NodeCatalogue.LayerIn);
        var mark = graph.ToScreen(new Point(box.Header.Right - 11, box.Header.Center.Y));
        var at = graph.TranslatePoint(mark, window)!.Value;

        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.FindControl<Avalonia.Controls.Primitives.Popup>("HelpPopup")!.IsOpen);
        var help = Assert.IsType<NodeHelp>(view.FindControl<Border>("HelpCard")!.DataContext);
        Assert.Equal(Strings.NodeHelp_layer_in, help.Text);
        Assert.Contains(help.Outputs, p => p.Name == Strings.NodePort_Fill);
        Assert.Empty(nodes.Selected); // asking doesn't pick the node up
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_gradient_bar_adds_drags_and_drops_off_a_colour_each_as_one_undo_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.gradient", new Point(0, 200));
        var gradient = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();
        var bar = window.GetVisualDescendants().OfType<GradientBar>().Single();
        bar.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        ValueList<PlacedColour> Row() => nodes.Graph!.Find(gradient)!.SettingOf("More colours") is ColoursSetting c ? c.Row : [];
        Point At(double place, double y) => bar.TranslatePoint(new Point(bar.At(place), y), window)!.Value;

        // A click on the bar adds the colour there; moving on before letting go places it.
        window.MouseDown(At(0.25, 8), MouseButton.Left);
        window.MouseMove(At(0.5, 8));
        window.MouseUp(At(0.5, 8), MouseButton.Left);
        Assert.Equal(0.5, Assert.Single(Row()).Place, 0.005);

        // Another, then dragged past the first by its mark.
        window.MouseDown(At(0.75, 8), MouseButton.Left);
        window.MouseUp(At(0.75, 8), MouseButton.Left);
        var last = Row()[1].Colour;
        window.MouseDown(At(0.75, 28), MouseButton.Left);
        window.MouseMove(At(0.6, 28));
        window.MouseMove(At(0.1, 28));
        window.MouseUp(At(0.1, 28), MouseButton.Left);
        Assert.Equal(last, Row()[0].Colour);
        Assert.Equal(0.1, Row()[0].Place, 0.005);

        // Off the bar it goes; Escape while dragging puts it back.
        window.MouseDown(At(0.1, 28), MouseButton.Left);
        window.MouseMove(At(0.1, 90));
        Assert.Single(Row());
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(2, Row().Count);
        window.MouseUp(At(0.1, 90), MouseButton.Left);
        window.MouseDown(At(0.1, 28), MouseButton.Left);
        window.MouseMove(At(0.1, 90));
        window.MouseUp(At(0.1, 90), MouseButton.Left);
        Assert.Single(Row());

        vm.UndoCommand.Execute(null);
        Assert.Equal(0.1, Row()[0].Place, 0.005);
        vm.UndoCommand.Execute(null);
        Assert.Equal([0.5, 0.75], Row().Select(c => Math.Round(c.Place, 2)));
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.Empty(Row());
        Assert.NotNull(nodes.Graph!.Find(gradient));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_faux_foils_colours_are_chosen_from_a_list_of_words_beside_the_box()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.Add(nodes.Choices.Single(c => c.Title == Strings.Recipe_faux_foil), new Point(0, 200));
        var foil = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();
        var row = Assert.IsType<TextSettingRow>(nodes.Settings.Single(r => r.Name == "Colours"));
        Assert.Equal(["gold", "silver", "rainbow"], row.Words);

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WordsButton" && b.DataContext == row);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var items = window.GetVisualDescendants().OfType<MenuItem>().Where(i => row.Words.Contains(i.Header)).ToList();
        Assert.Equal([true, false, false], items.Select(i => i.IsChecked));
        items[2].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new TextSetting("rainbow"), nodes.Graph!.Find(foil)!.Settings.Single(s => s.Name == "Colours").Value);
        vm.UndoCommand.Execute(null);
        Assert.Equal(new TextSetting("gold"), nodes.Graph!.Find(foil)!.Settings.Single(s => s.Name == "Colours").Value);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_colour_on_the_bar_is_set_by_its_boxes_and_removed_by_the_delete_key_not_the_node()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("colour.gradient-map", new Point(0, 200));
        var map = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();
        var row = Assert.IsType<ColoursSettingRow>(nodes.Settings.Single(r => r.Name == "More colours"));
        Assert.True(row.HasHint);
        row.Add(0.4);
        row.Release();
        Assert.True(row.HasSelected);

        dialogs.Colour = picker =>
        {
            picker.Hex = "FFC800";
            picker.CommitHex();
            return true;
        };
        await row.PickCommand.ExecuteAsync(null);
        row.PlaceText = "30";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new ColoursSetting([new PlacedColour(0.3, new RgbColour(255, 200, 0))]), nodes.Graph!.Find(map)!.SettingOf("More colours"));
        Assert.Same(row, nodes.Settings.Single(r => r.Name == "More colours")); // the bar stays the same bar

        window.GetVisualDescendants().OfType<GradientBar>().Single().Focus();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.Equal("40", row.PlaceText);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(nodes.Graph!.Find(map)!.SettingOf("More colours"));
        Assert.Single(vm.Project!.Design.Layers);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Points_say_how_many_they_are_and_when_a_spacing_gives_too_many()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs, 150); // 520 pt round: 5,200 at the closest spacing
        var layer = nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn).Id;
        nodes.AddNode("points.edge", new Point(0, 200));
        var edge = Assert.Single(nodes.Selected);
        nodes.AddNode("shape.fill-copies", new Point(200, 200));
        var copies = Assert.Single(nodes.Selected);
        Assert.True(nodes.Connect(layer, "Shape", edge, "Shape"));
        Assert.True(nodes.Connect(edge, "Points", copies, "Points"));
        Assert.True(nodes.Connect(copies, "Picture", nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut).Id, "Look"));
        var wire = nodes.Graph!.LinkInto(copies, "Points")!;
        Assert.Equal(Strings.Nodes_ManyPoints.Replace("{0}", "24", StringComparison.Ordinal), nodes.WireText[wire]);
        Assert.False(nodes.Problems.ContainsKey(edge));

        nodes.Select([edge]);
        var way = nodes.Settings.OfType<ChoiceSettingRow>().Single(r => r.Name == "Space by");
        way.Selected = way.Items.Single(i => i.Key == "spacing");
        Dispatcher.UIThread.RunJobs();
        Assert.False(nodes.WireText.ContainsKey(wire));
        Assert.False(nodes.Problems.ContainsKey(edge));
        ((LengthSettingRow)nodes.Settings.Single(r => r.Name == "Spacing")).Text = "0.01";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Strings.NodeProblem_TooManyPoints, nodes.Problems[edge]);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_row_of_colours_for_copies_is_all_its_own_and_never_empty()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("shape.fill-copies", new Point(0, 200));
        var copies = Assert.Single(nodes.Selected);
        Dispatcher.UIThread.RunJobs();
        ColoursSettingRow Colours() => Assert.IsType<ColoursSettingRow>(nodes.Settings.Single(r => r.Name == "Colours"));
        var row = Colours();
        Assert.False(row.HasEnds);
        Assert.Equal(3, row.Marks.Count);
        Assert.Equal(3, row.Bands.Count);
        Assert.Equal(Strings.Nodes_RowHint, row.Hint);

        // Its first colour can move and go as any other, but not the last one left.
        row.Hold(0);
        row.Move(0.25);
        row.Release();
        Assert.Equal(0.25, row.Marks[0].Place);
        row.RemoveCommand.Execute(null);
        row.Hold(0);
        row.Move(null);
        row.Release();
        Assert.Single(row.Marks);
        row.Hold(0);
        row.Move(null);
        row.Release();
        row.RemoveCommand.Execute(null);
        Assert.Single(row.Marks);
        Assert.Single(Assert.IsType<ColoursSetting>(nodes.Graph!.Find(copies)!.SettingOf("Colours")).Row);

        // Blended, they run into each other.
        var way = nodes.Settings.OfType<ChoiceSettingRow>().Single(r => r.Name == "Colour by");
        way.Selected = way.Items.Single(i => i.Key == "blended");
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Colours().Bands);
        Assert.Equal(Strings.Nodes_BarHint, Colours().Hint);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_picture_file_node_chooses_from_the_projects_pictures_or_adds_one()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.file", new Point(0, 200));
        var file = Assert.Single(nodes.Selected);
        Assert.True(nodes.Connect(file, "Picture", nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut).Id, "Look"));
        Assert.Equal(Strings.NodeProblem_NoPicture, nodes.Problems[file]);
        var row = Assert.IsType<AssetSettingRow>(nodes.Settings.Single(r => r.Name == "File"));
        row.Open();
        Assert.True(row.HasNone);

        using (var bitmap = new SkiaSharp.SKBitmap(40, 20))
        {
            bitmap.Erase(SkiaSharp.SKColors.Beige);
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(_temp.Sub("paper.png"), data.ToArray());
        }

        dialogs.Files.Enqueue(_temp.Sub("paper.png"));
        await row.ChooseFileAsync();
        Assert.Equal(new AssetSetting("paper.png"), nodes.Graph!.Find(file)!.SettingOf("File"));
        Assert.False(nodes.Problems.ContainsKey(file));
        for (var i = 0; i < 400 && Assert.IsType<AssetSettingRow>(nodes.Settings.Single(r => r.Name == "File")).Picture is null; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        row = Assert.IsType<AssetSettingRow>(nodes.Settings.Single(r => r.Name == "File"));
        Assert.NotNull(row.Picture);
        row.Open();
        var tile = Assert.Single(row.Tiles);
        Assert.Equal(("paper", true), (tile.Name, tile.IsChosen));

        File.Delete(vm.Project!.Session.Assets.PathOf("paper.png")!);
        nodes.Refresh();
        Assert.Equal(Strings.NodeProblem_PictureMissing, nodes.Problems[file]);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Copied_nodes_paste_at_the_pointer_and_onto_a_layer_without_a_look()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.ShowNodeEditor = true;
        vm.Mode = 1;
        var nodes = await WithLookAsync(vm, dialogs);
        nodes.AddNode("picture.blur", new Point(0, 200));
        Dispatcher.UIThread.RunJobs();
        var graph = window.GetVisualDescendants().OfType<NodeGraph>().Single();
        graph.Focus();
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        window.MouseMove(graph.TranslatePoint(new Point(150, 160), window)!.Value);
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);

        var pasted = nodes.Boxes.Single(b => b.Node.Id == Assert.Single(nodes.Selected));
        Assert.Equal(graph.ToPanel(new Point(150, 160)).X, pasted.Bounds.Center.X, 1.0);
        Assert.Equal(graph.ToPanel(new Point(150, 160)).Y, pasted.Bounds.Center.Y, 1.0);

        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);
        Assert.Single(nodes.Graph!.Nodes, n => n.Kind == "picture.blur");

        // Another layer, which has no look yet: it gets one.
        DrawRectangle(vm.Project!.Design, 80, 60, 120, 90);
        Assert.Null(nodes.Graph);
        graph.Focus();
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Assert.Single(nodes.Graph!.Nodes, n => n.Kind == "picture.blur");
        Assert.Equal(2, vm.Project.Design.Layers.Count); // the layer's own Paste stayed out of it
        await CloseAsync(window);
    }

    // Lets the background drawing of the wires' pictures finish.
    private static async Task PreviewsAsync(NodeEditorViewModel nodes)
    {
        Dispatcher.UIThread.RunJobs();
        while (nodes.IsDrawingPreviews)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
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

    private static async Task<NodeEditorViewModel> WithLookAsync(MainWindowViewModel vm, FakeDialogs dialogs, double right = 60)
    {
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, right, right - 20);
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
