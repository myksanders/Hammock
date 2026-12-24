using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

public sealed class DesignViewTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task The_design_tab_shows_the_designer_in_place_of_the_cards()
    {
        var (window, vm, _) = await OpenAsync();

        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.FindControl<ProjectView>("ProjectView")!.IsVisible);
        Assert.True(window.FindControl<DesignView>("DesignView")!.IsVisible);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_new_template_is_used_by_the_selected_set_and_opens_on_the_canvas()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = vm.Project!.Design;

        dialogs.Prompts.Enqueue("Unit frame");
        await design.NewTemplateCommand.ExecuteAsync(null);

        var item = Assert.Single(design.Templates);
        Assert.Equal("Unit frame", item.Name);
        Assert.True(item.IsSetTemplate);
        Assert.Same(item, design.SelectedTemplate);
        Assert.NotNull(design.Session);
        Assert.NotNull(design.Drawing);
        Assert.Equal(3, design.PreviewCards.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Drawing_a_rectangle_adds_a_selected_layer_whose_size_shows_in_millimetres()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);

        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        var row = Assert.Single(design.Layers);
        Assert.Equal(Strings.Layer_Rectangle, row.Name);
        Assert.Equal([row], design.SelectedLayers);
        Assert.True(design.HasSingleSelection);
        Assert.Equal("20 mm", design.Width);
        Assert.Equal("10 mm", design.Height);
        Assert.True(design.IsSelectTool);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Typing_a_width_resizes_the_layer_and_undo_puts_it_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        design.Width = "30";
        design.CommitProperties();

        Assert.Equal("30 mm", design.Width);
        var layer = design.Session!.Template.Layers.Single();
        Assert.Equal(Mm(30), LayerGeometry.LocalBounds(layer).Width * layer.Transform.ScaleX, 2);

        vm.UndoCommand.Execute(null);
        Assert.Equal("20 mm", design.Width);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_up_on_the_width_box_widens_the_layer_in_one_undo_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<NumberBox>().Single(b => b.Name == "WidthBox");
        var undoCount = vm.Project!.Document.UndoCount;

        var start = Centre(box, window);
        window.MouseDown(start, MouseButton.Left);
        for (var i = 1; i <= 5; i++)
        {
            window.MouseMove(start - new Point(0, i));
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(start - new Point(0, 5), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("25 mm", design.Width);
        Assert.False(box.IsFocused);
        Assert.Equal(undoCount + 1, vm.Project.Document.UndoCount);
        vm.UndoCommand.Execute(null);
        Assert.Equal("20 mm", design.Width);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_a_gradient_stops_place_goes_all_the_way_and_past_its_neighbour_it_stops_and_swaps()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));
        design.Appearance.FillKind = (int)PaintKind.Linear;
        design.Appearance.AddStopCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["0", "50", "100"], design.Appearance.Stops.Select(s => s.Position));
        var document = vm.Project!.Document;
        var undoCount = document.UndoCount;

        void Drag(int by)
        {
            var box = window.GetVisualDescendants().OfType<NumberBox>().Where(b => b.DataContext is StopRow).ElementAt(1);
            box.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var start = Centre(box, window);
            window.MouseDown(start, MouseButton.Left);
            for (var i = 1; i <= by; i++)
            {
                window.MouseMove(start - new Point(0, i));
                Dispatcher.UIThread.RunJobs();
            }

            window.MouseUp(start - new Point(0, by), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        Drag(8);
        Assert.Equal(["0", "58", "100"], design.Appearance.Stops.Select(s => s.Position));
        Assert.Equal(undoCount + 1, document.UndoCount);
        Assert.False(document.InGesture);

        design.Appearance.Stops[2].Position = "61";
        design.Appearance.Stops[2].Commit();
        Dispatcher.UIThread.RunJobs();
        Drag(10);
        Assert.Equal(["0", "61", "62"], design.Appearance.Stops.Select(s => s.Position));
        Assert.False(document.InGesture);
        DrawRectangle(design, 10, 60, 40, 80);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task With_the_preference_number_boxes_drag_left_to_right_and_shift_makes_bigger_steps()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        vm.Preferences.Set(vm.Preferences.Current with { NumberDrag = Hammock.Services.Preferences.NumberDrag.LeftRight });
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<NumberBox>().Single(b => b.Name == "WidthBox");

        var start = Centre(box, window);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(2, 0), RawInputModifiers.Shift);
        window.MouseMove(start + new Point(4, 0), RawInputModifiers.Shift);
        window.MouseUp(start + new Point(4, 0), MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("60 mm", design.Width);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Clicking_a_number_box_selects_its_text_to_type_over_and_the_arrow_keys_step_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<NumberBox>().Single(b => b.Name == "OpacityBox");

        var at = Centre(box, window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(box.IsFocused);
        Assert.Equal(box.Text, box.SelectedText);

        window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("90", design.Opacity);
        Assert.Equal(0.9, design.Session!.Template.Layers.Single().Opacity, 6);

        window.KeyPress(Key.Up, RawInputModifiers.Shift, PhysicalKey.ArrowUp, null);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("100", design.Opacity);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Text_that_is_not_a_length_is_put_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        design.X = "left a bit";
        design.CommitProperties();

        Assert.NotEqual("left a bit", design.X);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Hiding_a_layer_from_its_row_hides_it_on_the_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 60, 50);

        design.Layers.Single().ToggleVisibleCommand.Execute(null);

        Assert.False(design.Layers.Single().Visible);
        Assert.False(design.Session!.Template.Layers.Single().Visible);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_layers_in_the_panel_selects_them_on_the_canvas()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 40, 40);
        DrawRectangle(design, 60, 60, 90, 90);

        design.SelectLayers(design.Layers.Select(r => r.Id));

        Assert.Equal(2, design.Session!.Selection.Count);
        Assert.Equal(2, design.SelectedLayers.Count);
        Assert.False(design.HasSingleSelection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Moving_a_selection_leaves_the_layers_panels_selection_alone_and_shows_a_new_one_at_once()
    {
        // Showing the selection in the panel once per row and per pointer move made dragging many layers take
        // seconds per step (the lead's report, 2026-12-22).
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        foreach (var i in Enumerable.Range(0, 6))
        {
            DrawRectangle(design, 5 + i * 12, 10, 12 + i * 12, 20);
        }

        var panelChanges = 0;
        design.LayerSelectionChanged += (_, _) => panelChanges++;
        design.SelectLayers(design.Layers.Select(r => r.Id));
        Assert.Equal(1, panelChanges);

        var rows = 0;
        design.SelectedLayers.CollectionChanged += (_, _) => rows++;
        var session = design.Session!;
        session.Press(new PointD(8, 15), DragKeys.None, 1);
        foreach (var step in Enumerable.Range(1, 10))
        {
            session.DragTo(new PointD(8 + step, 15 + step), DragKeys.None, 1);
        }

        session.Release();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((1, 0), (panelChanges, rows));
        Assert.Equal(6, design.SelectedLayers.Count);
        Assert.Equal(6, window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "LayerList").Selection.SelectedIndexes.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Keys_choose_tools_and_group_like_illustrator()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        DrawRectangle(design, 10, 10, 40, 40);
        DrawRectangle(design, 60, 60, 90, 90);
        var view = window.FindControl<DesignView>("DesignView")!;
        view.FindControl<Controls.CardCanvas>("Canvas")!.Focus();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        Assert.True(design.IsEllipseTool);
        window.KeyPress(Key.V, RawInputModifiers.None, PhysicalKey.V, "v");
        Assert.True(design.IsSelectTool);

        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
        var group = Assert.IsType<GroupLayer>(design.Session!.Template.Layers.Single());
        Assert.Equal(3, design.Layers.Count);
        Assert.Equal(group.Id, design.Layers[0].Id);

        window.KeyPress(Key.G, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.G, "G");
        Assert.Equal(2, design.Session.Template.Layers.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Clicking_with_the_pen_and_pressing_enter_draws_an_open_path()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        window.FindControl<DesignView>("DesignView")!.FindControl<Controls.CardCanvas>("Canvas")!.Focus();
        window.KeyPress(Key.P, RawInputModifiers.None, PhysicalKey.P, "p");
        Assert.True(design.IsPenTool);

        Click(design, 20, 20);
        Click(design, 80, 20);
        Click(design, 80, 70);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");

        var path = Assert.IsType<PathLayer>(design.Session!.Template.Layers.Single());
        Assert.Equal(Strings.Layer_Path, design.Layers.Single().Name);
        Assert.Null(path.Fill);
        Assert.Null(design.Session.PenAnchors);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_fill_panel_shows_and_changes_the_selected_shapes_colour()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 60, 60);
        var appearance = design.Appearance;
        Assert.True(appearance.HasShapes);
        Assert.True(appearance.IsSolid);

        appearance.FillColour = "0 100 100 0";
        appearance.CommitFillColour();

        var shape = (ShapeLayer)design.Session!.Template.Layers.Single();
        Assert.Equal(new SolidPaint(new CmykColour(0, 100, 100, 0)), shape.Fill);
        Assert.Equal("0 100 100 0", appearance.FillColour);

        appearance.FillColour = "not a colour";
        appearance.CommitFillColour();
        Assert.Equal("0 100 100 0", appearance.FillColour);

        vm.UndoCommand.Execute(null);
        Assert.NotEqual("0 100 100 0", appearance.FillColour);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_a_linear_fill_makes_a_gradient_whose_angle_and_stops_can_be_typed()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 60, 60);
        var appearance = design.Appearance;

        appearance.FillKind = (int)PaintKind.Linear;

        var shape = (ShapeLayer)design.Session!.Template.Layers.Single();
        var made = Assert.IsType<LinearGradient>(shape.Fill);
        Assert.NotEqual(made.Stops[0].Colour, made.Stops[1].Colour);
        Assert.True(appearance.IsLinear);
        Assert.Equal(2, appearance.Stops.Count);

        appearance.Angle = "90";
        appearance.CommitAngle();
        appearance.AddStopCommand.Execute(null);
        Assert.Equal(3, appearance.Stops.Count);

        var gradient = Assert.IsType<LinearGradient>(((ShapeLayer)design.Session.Template.Layers.Single()).Fill);
        Assert.Equal(3, gradient.Stops.Count);
        Assert.Equal(90, TemplateEdits.AngleOf(gradient), 3);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_outline_can_be_turned_off_and_given_a_width_and_dashes()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 60, 60);
        var appearance = design.Appearance;

        appearance.OutlineWidth = "3";
        appearance.Dashes = "4 2";
        appearance.CommitOutline();

        var stroke = ((ShapeLayer)design.Session!.Template.Layers.Single()).Stroke!;
        Assert.Equal(3, stroke.Width.Points, 3);
        Assert.Equal(2, stroke.Dashes.Count);

        appearance.HasOutline = false;
        Assert.Null(((ShapeLayer)design.Session.Template.Layers.Single()).Stroke);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Every_item_of_a_swatchs_right_click_menu_can_be_chosen()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        DrawRectangle(design, 10, 10, 60, 60);
        dialogs.Prompts.Enqueue("Gold");
        await design.Swatches.NewSwatchCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var chip = window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is SwatchRow);
        var menu = chip.ContextMenu!;
        menu.Open(chip);
        Dispatcher.UIThread.RunJobs();

        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal(3, items.Count);
        Assert.All(items, item =>
        {
            Assert.NotNull(item.Command);
            Assert.True(item.IsEffectivelyEnabled, $"{item.Header} can't be chosen.");
        });

        menu.Close();
        items.Last().Command!.Execute(items.Last().CommandParameter);
        Assert.Empty(vm.Project!.Document.Current.Swatches);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Every_item_of_the_template_and_set_menus_can_be_chosen()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();

        foreach (var name in new[] { "TemplateList", "SetList" })
        {
            var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == name);
            var menu = list.ContextMenu!;
            menu.Open(list);
            Dispatcher.UIThread.RunJobs();
            Assert.All(menu.Items.OfType<MenuItem>(), item =>
            {
                Assert.NotNull(item.Command);
                Assert.True(item.IsEffectivelyEnabled, $"{item.Header} can't be chosen.");
            });
            menu.Close();
        }

        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Right_clicking_a_template_selects_it_so_its_menu_acts_on_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        dialogs.Prompts.Enqueue("Spell frame");
        await design.NewTemplateCommand.ExecuteAsync(null);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "TemplateList");
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Frame");
        Dispatcher.UIThread.RunJobs();

        var row = list.ContainerFromItem(design.Templates.Single(t => t.Name == "Spell frame"))!;
        var at = row.TranslatePoint(new Avalonia.Point(10, row.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Spell frame", design.SelectedTemplate!.Name);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_new_swatch_takes_the_shapes_colour_and_recolouring_it_recolours_the_shape()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 60, 60);
        design.Appearance.FillColour = "0 20 80 10";
        design.Appearance.CommitFillColour();

        dialogs.Prompts.Enqueue("Gold");
        await design.Swatches.NewSwatchCommand.ExecuteAsync(null);

        var row = Assert.Single(design.Swatches.Swatches);
        Assert.Equal("Gold", row.Name);
        var swatch = Assert.Single(vm.Project!.Document.Current.Swatches);
        var shape = (ShapeLayer)design.Session!.Template.Layers.Single();
        Assert.Equal(new SolidPaint(new SwatchColour(swatch.Id)), shape.Fill);
        Assert.Equal("Gold", design.Appearance.FillColour);

        dialogs.Colour = picker =>
        {
            (picker.Cyan, picker.Magenta, picker.Yellow, picker.Black) = ("0", "0", "0", "100");
            picker.CommitCmyk();
            return true;
        };
        await design.Swatches.EditColourCommand.ExecuteAsync(row);
        Assert.Equal(new CmykColour(0, 0, 0, 100), vm.Project.Document.Current.Swatches.Single().Colour);

        design.Swatches.DeleteCommand.Execute(design.Swatches.Swatches.Single());
        Assert.True(design.Swatches.IsEmpty);
        Assert.Equal(new SolidPaint(new CmykColour(0, 0, 0, 100)), ((ShapeLayer)design.Session.Template.Layers.Single()).Fill);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_clipping_mask_keys_clip_the_selection_and_release_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        DrawRectangle(design, 10, 10, 40, 40);
        DrawRectangle(design, 20, 20, 90, 90);
        window.FindControl<DesignView>("DesignView")!.FindControl<Controls.CardCanvas>("Canvas")!.Focus();

        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        window.KeyPress(Key.D7, RawInputModifiers.Control, PhysicalKey.Digit7, "7");

        var group = Assert.IsType<GroupLayer>(design.Session!.Template.Layers.Single());
        Assert.True(group.Clips);
        Assert.Equal(Strings.Layer_ClipGroup, design.Layers[0].Name);

        window.KeyPress(Key.D7, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.Digit7, "7");
        Assert.False(((GroupLayer)design.Session.Template.Layers.Single()).Clips);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Sizes_and_turns_typed_in_the_panel_keep_the_reference_point_still()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, Mm(10), Mm(20), Mm(30), Mm(30));
        PointD Centre() => LayerGeometry.CardBounds(design.Session!.Template, design.Session.Selection[0]) is var b ? new(b.X + (b.Width / 2), b.Y + (b.Height / 2)) : default;

        // The centre, by default, as in Illustrator: X and Y give it.
        Assert.Equal(4, design.ReferenceIndex);
        Assert.Equal(("20 mm", "25 mm"), (design.X, design.Y));

        design.Rotation = "90";
        design.CommitProperties();
        Assert.Equal(Mm(20), Centre().X, 3);
        Assert.Equal(Mm(25), Centre().Y, 3);
        Assert.Equal(("20 mm", "25 mm", "90"), (design.X, design.Y, design.Rotation));

        design.Rotation = "0";
        design.Width = "40";
        design.CommitProperties();
        Assert.Equal(Mm(20), Centre().X, 3);

        // The top left: X and Y give that corner, and a width typed grows the layer to the right.
        design.ReferenceIndex = 0;
        Assert.Equal(("0 mm", "20 mm"), (design.X, design.Y));
        design.Width = "10";
        design.CommitProperties();
        var box = LayerGeometry.CardBounds(design.Session!.Template, design.Session.Selection[0]);
        Assert.Equal(0, box.X, 3);
        Assert.Equal(Mm(10), box.Width, 3);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_groups_position_is_where_its_contents_start()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, Mm(10), Mm(20), Mm(30), Mm(40));
        DrawRectangle(design, Mm(15), Mm(30), Mm(50), Mm(60));
        design.Session!.SelectAll();
        design.Session.Group();
        Dispatcher.UIThread.RunJobs();
        design.ReferenceIndex = 0; // the top left
        Assert.Equal("10 mm", design.X);
        Assert.Equal("20 mm", design.Y);

        design.X = "5";
        design.CommitProperties();

        Assert.Equal("5 mm", design.X);
        Assert.Equal("20 mm", design.Y);
        var moved = LayerGeometry.CardBounds(design.Session.Template, design.Session.Selection[0]);
        Assert.Equal(Mm(5), moved.X, 3);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_artboard_is_an_accent_outline_until_preferences_say_otherwise()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = window.FindControl<DesignView>("DesignView")!.FindControl<Controls.CardCanvas>("Canvas")!;
        Assert.False(canvas.ArtboardFilled);
        Assert.Null(canvas.ArtboardBrush);

        dialogs.Preferences = prefs =>
        {
            prefs.ArtboardStyle = 1;
            prefs.ColourChoice = 1;
            prefs.CustomColour = "112233";
            prefs.CommitCustomColour();
            Assert.Equal("#112233", prefs.CustomColour);

            prefs.CustomColour = "not a colour";
            prefs.CommitCustomColour();
            Assert.Equal("#112233", prefs.CustomColour);
            return Task.CompletedTask;
        };
        await vm.ShowPreferencesCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.ArtboardFilled);
        Assert.Equal(Avalonia.Media.Color.Parse("#112233"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(canvas.ArtboardBrush).Color);

        dialogs.Preferences = prefs =>
        {
            prefs.ColourChoice = 0;
            return Task.CompletedTask;
        };
        await vm.ShowPreferencesCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ArtboardBrush);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_text_frame_takes_typed_words_with_fields_in_braces()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 40);
        var text = design.Text;
        Assert.True(text.HasText);
        Assert.Equal(Strings.Layer_Text, text.Words);

        text.Words = "{name} costs {Cost}";
        text.CommitWords();

        var frame = Assert.IsType<TextLayer>(design.Session!.Template.Layers.Single());
        var schema = vm.Project!.Document.Current.Schema;
        Assert.Equal([new FieldText(schema.FindByName("Name")!.Id), new LiteralText(" costs "), new FieldText(schema.FindByName("Cost")!.Id)], frame.Paragraphs[0].Content);
        Assert.Equal("{Name} costs {Cost}", text.Words);
        Assert.Contains("Card", design.Drawing!.Texts().Single().Text.Text, StringComparison.Ordinal);

        text.Words = "Power {Power}";
        text.CommitWords();
        Assert.Equal(Wording.Format(Strings.Text_UnknownFieldOrSymbol, "Power"), text.WordsProblem);
        Assert.Equal(frame, design.Session.Template.Layers.Single());
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_text_panel_sets_size_spacing_alignment_and_shrinking()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 40);
        var text = design.Text;
        TextLayer Frame() => (TextLayer)design.Session!.Template.Layers.Single();
        TextStyle Style() => Frame().Paragraphs[0].Style;

        text.Size = "14";
        text.CommitSize();
        text.Leading = "150%";
        text.CommitLeading();
        text.AlignCommand.Execute(TextAlignment.Right);
        text.AlignInFrameCommand.Execute(VerticalAlignment.Bottom);
        text.Shrink = true;

        Assert.Equal(Hammock.Model.Units.Length.Point(14), Style().Size);
        Assert.Equal(1.5, Style().Leading, 6);
        Assert.Equal(TextAlignment.Right, Style().Alignment);
        Assert.True(text.IsRight);
        Assert.Equal(VerticalAlignment.Bottom, Frame().Fit.VerticalAlignment);
        Assert.Equal(0.6, Frame().Fit.ShrinkTo);
        Assert.Equal("14 pt", text.Size);
        Assert.Equal("150%", text.Leading);
        Assert.Equal("60%", text.ShrinkTo);

        text.ShrinkTo = "45%";
        text.CommitShrinkTo();
        Assert.Equal(0.45, Frame().Fit.ShrinkTo!.Value, 6);
        text.ShrinkTo = "120%";
        text.CommitShrinkTo();
        Assert.Equal("45%", text.ShrinkTo);

        text.SpaceAfter = "3";
        text.CommitSpaceAfter();
        text.Divider = true;
        Assert.Equal(Hammock.Model.Units.Length.Point(3), Style().SpaceAfter);
        Assert.Equal(Hammock.Model.Units.Length.Point(0.5m), Style().Divider!.Thickness);
        text.DividerThickness = "1";
        text.DividerColour = "0 0 0 50";
        text.CommitDivider();
        Assert.Equal(new ParagraphDivider(new CmykColour(0, 0, 0, 50), Hammock.Model.Units.Length.Point(1)), Style().Divider);
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);

        text.Leading = "lots";
        text.CommitLeading();
        Assert.Equal("150%", text.Leading);

        vm.UndoCommand.Execute(null);
        Assert.Equal("14 pt", text.Size);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_text_panel_adds_chooses_and_styles_paragraphs_one_by_one()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 60);
        var text = design.Text;
        TextLayer Frame() => (TextLayer)design.Session!.Template.Layers.Single();
        Assert.True(text.IsSingle);
        Assert.False(text.HasParagraphs);

        text.AddParagraphCommand.Execute(null);
        Assert.Equal(2, Frame().Paragraphs.Count);
        Assert.Equal(1, text.SelectedParagraph);
        Assert.True(text.HasParagraphs);
        text.Words = "{Cost}";
        text.CommitWords();
        text.Size = "6";
        text.CommitSize();

        Assert.Equal([new LiteralText(Strings.Layer_Text)], Frame().Paragraphs[0].Content);
        Assert.Equal(Hammock.Model.Units.Length.Point(6), Frame().Paragraphs[1].Style.Size);
        Assert.NotEqual(Hammock.Model.Units.Length.Point(6), Frame().Paragraphs[0].Style.Size);
        Assert.Equal(Wording.Format(Strings.Text_ParagraphItem, 2, "{Cost}"), text.Paragraphs[1].Label);

        text.SelectedParagraph = 0;
        Assert.Equal(Strings.Layer_Text, text.Words);
        text.MoveParagraphDownCommand.Execute(null);
        Assert.Equal(1, text.SelectedParagraph);
        Assert.Equal(Strings.Layer_Text, text.Words);

        // A style made from the chosen paragraph: changing the look then changes the style and every paragraph in it.
        dialogs.Prompts.Enqueue("Rules");
        await text.NewParagraphStyleCommand.ExecuteAsync(null);
        var style = Assert.Single(vm.Project!.Document.Current.ParagraphStyles);
        Assert.True(text.IsStyled);
        Assert.Equal("Rules", text.ParagraphStyle!.Label);
        text.SelectedParagraph = 0;
        text.ParagraphStyle = text.ParagraphStyles.Single(s => s.Id == style.Id);
        Assert.Equal(style.Id, Frame().Paragraphs[0].Linked);

        text.Leading = "200%";
        text.CommitLeading();
        Assert.All(Frame().Paragraphs, p => Assert.Equal(2, p.Style.Leading, 6));
        Assert.Equal(2, vm.Project.Document.Current.ParagraphStyles.Single().Style.Leading, 6);

        // None: the paragraph keeps the look, and is styled on its own from then on.
        text.ParagraphStyle = text.ParagraphStyles[0];
        text.Leading = "100%";
        text.CommitLeading();
        Assert.Null(Frame().Paragraphs[0].Linked);
        Assert.Equal(1, Frame().Paragraphs[0].Style.Leading, 6);
        Assert.Equal(2, Frame().Paragraphs[1].Style.Leading, 6);

        text.SelectedParagraph = 1;
        text.DeleteParagraphStyleCommand.Execute(null);
        Assert.Empty(vm.Project.Document.Current.ParagraphStyles);
        Assert.Equal(2, Frame().Paragraphs[1].Style.Leading, 6);

        text.RemoveParagraphCommand.Execute(null);
        Assert.Single(Frame().Paragraphs);
        Assert.False(text.HasParagraphs);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_a_face_and_a_colour_changes_the_text()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 40);
        var text = design.Text;

        text.Face = text.Faces.Single(f => f.Weight == TextStyle.Bold && f.Italic);
        text.Colour = "0 100 100 0";
        text.CommitColour();

        var style = ((TextLayer)design.Session!.Template.Layers.Single()).Paragraphs[0].Style;
        Assert.Equal((TextStyle.Bold, true), (style.Weight, style.Italic));
        Assert.Equal(new CmykColour(0, 100, 100, 0), style.Colour);
        Assert.Equal("Bold Italic", text.Face!.Label);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_font_the_computer_and_project_lack_is_shown_as_missing_and_said_so()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 40);

        design.Session!.SetTextStyle(Hammock.Services.Editing.EditLabels.Font, s => s with { FontFamily = "No Such Font Anywhere" });
        Dispatcher.UIThread.RunJobs();

        var text = design.Text;
        Assert.True(text.Family!.Missing);
        Assert.Equal(Wording.Format(Strings.Text_Missing, "No Such Font Anywhere"), text.Family.Label);
        Assert.Equal(Strings.Text_FontMissing, text.Notice);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Adding_a_font_copies_it_into_the_project_and_refuses_other_files()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var font = Path.Combine(Repo.Root, "src", "Hammock.App", "Assets", "Fonts", "ChakraPetch-Bold.ttf");
        var notes = _temp.Sub("notes.txt");
        File.WriteAllText(notes, "not a font");
        dialogs.FontFiles.Enqueue([font, notes]);

        await design.Text.AddFontCommand.ExecuteAsync(null);

        Assert.True(File.Exists(Path.Combine(vm.Project!.Session.Path, "fonts", "ChakraPetch-Bold.ttf")));
        Assert.Equal(Wording.Format(Strings.Text_NotAFont, "notes.txt"), vm.Message);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_swatch_colours_a_selected_text_frames_words()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawText(design, 10, 10, 150, 40);
        dialogs.Prompts.Enqueue("Ink");
        await design.Swatches.NewSwatchCommand.ExecuteAsync(null);
        var swatch = design.Swatches.Swatches.Single();
        Assert.Equal(new SwatchColour(swatch.Id), ((TextLayer)design.Session!.Template.Layers.Single()).Paragraphs[0].Style.Colour);
        design.Text.Colour = "0 100 100 0";
        design.Text.CommitColour();

        design.Swatches.ApplyCommand.Execute(swatch);

        Assert.Equal(new SwatchColour(swatch.Id), ((TextLayer)design.Session!.Template.Layers.Single()).Paragraphs[0].Style.Colour);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_t_key_chooses_the_text_tool()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        window.FindControl<DesignView>("DesignView")!.FindControl<Controls.CardCanvas>("Canvas")!.Focus();

        window.KeyPress(Key.T, RawInputModifiers.None, PhysicalKey.T, "t");

        Assert.True(design.IsTextTool);
        await CloseAsync(window);
    }

    private static void DrawText(DesignViewModel design, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(DesignTool.Text);
        var session = design.Session!;
        session.Press(new PointD(x1, y1), default, 1);
        session.DragTo(new PointD(x2, y2), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(DesignViewModel design, double x, double y)
    {
        var session = design.Session!;
        session.Press(new PointD(x, y), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static double Mm(double mm) => mm * 72 / 25.4;

    private static void DrawRectangle(DesignViewModel design, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        var session = design.Session!;
        session.Press(new PointD(x1, y1), default, 1);
        session.DragTo(new PointD(x2, y2), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task The_symbols_panel_adds_a_picture_makes_one_of_shapes_and_sets_how_it_sits_in_text()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var symbols = design.Symbols;
        Assert.True(symbols.IsEmpty);

        // A picture file: copied into the project, named after the file, with a preview once it is read.
        dialogs.GraphicFiles.Enqueue([WritePng("mana.png", 60, 60)]);
        await symbols.AddFromFilesCommand.ExecuteAsync(null);
        var mana = Assert.Single(vm.Project!.Document.Current.Symbols);
        Assert.Equal(("mana", new PictureArt("mana.png")), (mana.Name, mana.Art));
        Assert.Equal(mana.Id, symbols.Selected?.Id);
        Assert.Equal("{mana}", symbols.Selected!.Code);
        await Until(() => symbols.Symbols.Single().Preview is not null);

        // Its placement, size and colour.
        symbols.PlacementIndex = 1;
        symbols.Size = "80%";
        symbols.CommitSize();
        symbols.Tint = true;
        mana = vm.Project.Document.Current.FindSymbol(mana.Id)!;
        Assert.Equal((SymbolPlacement.Centred, 0.8, true), (mana.Placement, mana.Scale, mana.Tint));
        symbols.Size = "nothing";
        symbols.CommitSize();
        Assert.Equal("80%", symbols.Size);

        // The selected shapes, as a drawing; the template keeps them.
        DrawRectangle(design, 10, 10, 40, 30);
        dialogs.Prompts.Enqueue("Box");
        await symbols.FromSelectionCommand.ExecuteAsync(null);
        var box = vm.Project.Document.Current.FindSymbol("Box")!;
        Assert.IsType<DrawnArt>(box.Art);
        Assert.Equal(30, box.Width.Points, 3);
        Assert.Single(design.Session!.Template.Layers);
        Assert.Equal(2, symbols.Symbols.Count);

        // A text frame shows it where its words say {Box}.
        DrawText(design, 10, 50, 150, 100);
        design.Text.Words = "Pay {Box} now";
        design.Text.CommitWords();
        Assert.Null(design.Text.WordsProblem);
        Assert.Equal("Pay {Box} now", design.Text.Words);
        await Until(() => design.Sources.Frames.Any(f => f.Set.Symbols.Count == 1));

        dialogs.Prompts.Enqueue("Crate");
        await symbols.Symbols.Single(r => r.Name == "Box").RenameCommand.ExecuteAsync(null);
        symbols.Symbols.Single(r => r.Name == "Crate").DeleteCommand.Execute(null);
        Assert.Single(vm.Project.Document.Current.Symbols);
        await Until(() => design.Sources.Frames.Any(f => f.Set.HasUnknownSymbols));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_keywords_panel_suggests_words_from_the_cards_to_add_or_dismiss()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var keywords = (await WithTemplateAsync(vm, dialogs)).Keywords;
        Assert.True(keywords.ShowsEmptyHint);

        var project = vm.Project!;
        var rules = project.Document.Current.Schema.Fields.Single(f => f.Name == "Rules").Id;
        var card = project.Document.Current.Cards.Keys.First();
        project.Document.Edit("Test", t => t.SetValue(card, rules, new Hammock.Model.TextValue("Haste (This can attack at once.)\nWard (It can't be a target.)")));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Haste", "Ward"], keywords.Suggestions.Select(s => s.Word));
        Assert.False(keywords.ShowsEmptyHint);

        keywords.Suggestions[0].AddCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Haste", keywords.Selected?.Name);
        Assert.Equal("This can attack at once.", keywords.Reminder);

        Assert.Single(keywords.Suggestions).DismissCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(keywords.HasSuggestions);
        Assert.Equal(["Ward"], vm.Preferences.Current.NotKeywords);
        Assert.Single(project.Document.Current.Keywords);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_keywords_panel_keeps_the_glossary_and_a_paragraph_chooses_to_style_them()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var keywords = design.Keywords;
        Assert.True(keywords.IsEmpty);
        Assert.True(keywords.HasTemplate);
        Assert.True(keywords.Reminders);

        // A new keyword, chosen, bold, reminded after its first use.
        dialogs.Prompts.Enqueue("Flying");
        await keywords.AddCommand.ExecuteAsync(null);
        var flying = Assert.Single(vm.Project!.Document.Current.Keywords);
        Assert.Equal(flying.Id, keywords.Selected?.Id);
        Assert.Equal((1, 0, 1), (keywords.LookIndex, keywords.FontIndex, keywords.UseIndex));

        // Its spellings, look, colour and reminder; a spelling that is its own name is left out, and said so.
        keywords.Spellings = "flies, flying";
        keywords.CommitSpellings();
        Assert.Equal("flies", keywords.Spellings);
        Assert.NotNull(vm.Message);
        keywords.LookIndex = 4;
        keywords.Colour = "#C00000";
        keywords.CommitColour();
        keywords.Reminder = "It can't be blocked.";
        keywords.CommitReminder();
        keywords.UseIndex = 2;
        flying = vm.Project.Document.Current.FindKeyword(flying.Id)!;
        Assert.Equal(new CharacterStyle(null, TextStyle.Bold, true, new RgbColour(192, 0, 0)), flying.Style);
        Assert.Equal(["flies"], flying.Spellings);
        Assert.Equal(("It can't be blocked.", ReminderUse.EveryUse), (flying.Reminder, flying.ShowReminder));
        Assert.Equal("flies", keywords.Keywords.Single().Also);
        keywords.Colour = "";
        keywords.CommitColour();
        Assert.Null(vm.Project.Document.Current.FindKeyword(flying.Id)!.Style.Colour);

        // The reminder look, for every keyword.
        keywords.ReminderLookIndex = 5;
        Assert.Equal(new CharacterStyle(Weight: TextStyle.Regular, Italic: false), vm.Project.Document.Current.ReminderStyle);

        // A paragraph styles keywords only once its Rules text box is ticked.
        DrawText(design, 10, 50, 150, 100);
        design.Text.Words = "Flying fox flies";
        design.Text.CommitWords();
        Assert.False(design.Text.RulesText);
        string Shown() => CardEvaluator.Evaluate(vm.Project!.Document.Current, design.Session!.Template, Card()).Ops.OfType<TextOp>().Single().Text;
        Assert.Equal("Flying fox flies", Shown());
        design.Text.RulesText = true;
        Assert.True(design.Session!.Template.AllLayers().OfType<TextLayer>().Single().Paragraphs[0].Style.RulesText);
        Assert.Equal("Flying (It can't be blocked.) fox flies (It can't be blocked.)", Shown());

        // The template can turn reminders off.
        keywords.Reminders = false;
        Assert.False(design.Session.Template.Reminders);
        Assert.Equal("Flying fox flies", Shown());

        // A frame's own words can name a keyword in braces, as card data can.
        design.Text.Words = "Gains {flying}";
        design.Text.CommitWords();
        Assert.Null(design.Text.WordsProblem);
        Assert.Equal("Gains flying", Shown());

        dialogs.Prompts.Enqueue("Soaring");
        await keywords.Keywords.Single().RenameCommand.ExecuteAsync(null);
        Assert.Equal("Soaring", vm.Project.Document.Current.Keywords.Single().Name);
        keywords.Keywords.Single().DeleteCommand.Execute(null);
        Assert.Empty(vm.Project.Document.Current.Keywords);
        Assert.True(keywords.IsEmpty);
        await CloseAsync(window);

        Model.Card Card() => new(Model.CardId.New(), vm.Project!.Document.Current.Sets[0].Id, System.Collections.Immutable.ImmutableDictionary<Model.FieldId, Model.FieldValue>.Empty);
    }

    [AvaloniaFact]
    public async Task The_text_rules_panel_adds_ready_made_rules_explains_broken_patterns_and_keeps_rules_to_templates()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var rules = design.TextRules;
        Assert.True(rules.IsEmpty);
        DrawText(design, 10, 50, 150, 100);
        design.Text.Words = "Draw 2 (then discard 1).";
        design.Text.CommitWords();
        design.Text.RulesText = true;
        IReadOnlyList<TextRun> Runs() =>
            [.. CardEvaluator.Evaluate(vm.Project!.Document.Current, design.Session!.Template, Card()).Ops.OfType<TextOp>().Single().Paragraphs[0].Content.Runs];

        // A ready-made rule, chosen, named after what it does, styling at once.
        rules.AddCommand.Execute("Brackets");
        var brackets = Assert.Single(vm.Project!.Document.Current.TextRules);
        Assert.Equal((brackets.Id, Strings.TextRules_PresetBrackets), (rules.Selected?.Id, brackets.Name));
        Assert.Equal(CharacterStyle.ItalicText, Runs().Single(r => r.Text == "(then discard 1)").Style);
        Assert.Equal(3, rules.LookIndex); // italic
        Assert.True(rules.AllTemplates);
        Assert.False(rules.HasProblem);

        // A pattern of one's own: a broken one is kept and explained, and styles nothing.
        rules.AddCommand.Execute("Blank");
        Assert.True(rules.HasProblem);
        rules.Pattern = @"\d+(";
        rules.CommitPattern();
        Assert.True(rules.HasProblem);
        Assert.True(rules.Rules[1].IsBroken);
        rules.Pattern = @"\d+";
        rules.CommitPattern();
        Assert.False(rules.HasProblem);
        rules.LookIndex = 2;
        rules.Colour = "#C00000";
        rules.CommitColour();
        var black = new CharacterStyle(null, 900, null, new RgbColour(192, 0, 0));
        Assert.Equal(black, vm.Project.Document.Current.TextRules[1].Style);
        Assert.Equal(black, Runs().Single(r => r.Text == "2").Style);
        Assert.Equal(black.Over(CharacterStyle.ItalicText), Runs().Single(r => r.Text == "1").Style); // laid over the brackets

        // Kept to some templates: unticking starts on the one being designed.
        rules.AllTemplates = false;
        Assert.Equal([design.Session!.TemplateId], vm.Project.Document.Current.TextRules[1].Templates!.Value);
        Assert.True(Assert.Single(rules.Templates).Chosen);
        rules.Templates[0].Chosen = false;
        Assert.Empty(vm.Project.Document.Current.TextRules[1].Templates!.Value);
        Assert.Null(Runs().Single(r => r.Text.Contains("Draw 2", StringComparison.Ordinal)).Style);

        // Switched off, moved, renamed and deleted from its row.
        rules.Rules[0].Enabled = false;
        Assert.False(vm.Project.Document.Current.TextRules[0].Enabled);
        Assert.DoesNotContain(Runs(), r => r.Style is not null);
        rules.Rules[1].MoveUpCommand.Execute(null);
        Assert.Equal(brackets.Id, vm.Project.Document.Current.TextRules[1].Id);
        dialogs.Prompts.Enqueue("Numbers");
        await rules.Rules[0].RenameCommand.ExecuteAsync(null);
        Assert.Equal("Numbers", vm.Project.Document.Current.TextRules[0].Name);
        await rules.Counting;
        Assert.All(rules.Rules, r => Assert.NotEmpty(r.Cards));
        rules.Rules[0].DeleteCommand.Execute(null);
        rules.Rules[0].DeleteCommand.Execute(null);
        Assert.True(rules.IsEmpty);
        await CloseAsync(window);

        Model.Card Card() => new(Model.CardId.New(), vm.Project!.Document.Current.Sets[0].Id, System.Collections.Immutable.ImmutableDictionary<Model.FieldId, Model.FieldValue>.Empty);
    }

    [AvaloniaFact]
    public async Task A_placed_picture_is_copied_in_and_drawn_once_it_has_been_read()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var picture = WritePng("Gold frame.png", 300, 150);
        dialogs.GraphicFiles.Enqueue([picture]);

        await design.PlaceCommand.ExecuteAsync(null);

        var layer = Assert.IsType<ImageLayer>(Assert.Single(design.Session!.Template.Layers));
        Assert.Equal(("Gold frame.png", "Gold frame"), (layer.Asset, layer.Name));
        Assert.Equal(25.4, layer.Width.Millimetres, 2); // 300 pixels at the 300 per inch assumed when a file says nothing
        Assert.Equal(12.7, layer.Height.Millimetres, 2);
        Assert.True(File.Exists(Path.Combine(vm.Project!.Session.Path, "assets", "Gold frame.png")));
        Assert.Equal([layer.Id], design.Session.Selection);

        await Until(() => design.Sources.Asset("Gold frame.png") is not null);
        Assert.Equal(300, design.Sources.Asset("Gold frame.png")!.Image.Width);
        Assert.Empty(design.Sources.MissingPictures);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_picture_whose_file_is_deleted_is_marked_missing()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        dialogs.GraphicFiles.Enqueue([WritePng("icon.png", 40, 40)]);
        await design.PlaceCommand.ExecuteAsync(null);
        await Until(() => design.Sources.Asset("icon.png") is not null);

        File.Delete(Path.Combine(vm.Project!.Session.Path, "assets", "icon.png"));

        await Until(() => design.Sources.MissingPictures.Count == 1);
        Assert.Null(design.Sources.Asset("icon.png"));
        Assert.Equal("icon.png", design.Sources.MissingPictures[0].Picture.Asset);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_picture_saved_again_from_another_app_is_read_afresh()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        dialogs.GraphicFiles.Enqueue([WritePng("icon.png", 40, 40)]);
        await design.PlaceCommand.ExecuteAsync(null);
        await Until(() => design.Sources.Asset("icon.png") is not null);

        File.Copy(WritePng("bigger.png", 80, 80), Path.Combine(vm.Project!.Session.Path, "assets", "icon.png"), overwrite: true);

        await Until(() => design.Sources.Asset("icon.png")?.Image.Width == 80);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_placed_svg_drawing_becomes_layers_and_says_what_it_left_out()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var drawing = _temp.Sub("crest.svg");
        File.WriteAllText(drawing, """
            <svg xmlns="http://www.w3.org/2000/svg" width="20mm" height="10mm" viewBox="0 0 20 10">
              <g id="shield"><rect width="20" height="10" fill="#c00"/></g>
              <text>Crest</text>
            </svg>
            """);
        dialogs.GraphicFiles.Enqueue([drawing]);

        await design.PlaceCommand.ExecuteAsync(null);

        var group = Assert.IsType<GroupLayer>(Assert.Single(design.Session!.Template.Layers));
        Assert.Equal("crest", group.Name);
        Assert.Equal("shield", Assert.Single(group.Layers).Name);
        Assert.False(Directory.Exists(Path.Combine(vm.Project!.Session.Path, "assets")));
        Assert.Equal(Wording.Format(Strings.Design_LeftOut, "crest.svg", Strings.Design_LeftOut_Text), vm.Message);
        Assert.Equal(Strings.Edit_PlaceGraphic, Strings.ResourceManager.GetString("Edit_" + vm.Project.Document.UndoLabel, Strings.Culture));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Files_that_are_not_graphics_or_cannot_be_read_are_refused()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var notes = _temp.Sub("notes.txt");
        File.WriteAllText(notes, "words");
        var broken = _temp.Sub("broken.png");
        File.WriteAllText(broken, "not really a picture");

        dialogs.GraphicFiles.Enqueue([notes]);
        await design.PlaceCommand.ExecuteAsync(null);
        Assert.Equal(Wording.Format(Strings.Design_NotAGraphic, "notes.txt"), vm.Message);

        dialogs.GraphicFiles.Enqueue([broken]);
        await design.PlaceCommand.ExecuteAsync(null);
        Assert.Equal(Wording.Format(Strings.Design_CannotReadGraphic, "broken.png"), vm.Message);

        Assert.Empty(design.Session!.Template.Layers);
        Assert.False(Directory.Exists(Path.Combine(vm.Project!.Session.Path, "assets")));
        await CloseAsync(window);
    }

    private string WritePng(string name, int width, int height)
    {
        var path = _temp.Sub(name);
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(new SkiaSharp.SKColor(0xC0, 0x90, 0x30));
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    /// <summary>Lets the UI thread run until <paramref name="condition"/> holds: pictures are read in the background.</summary>
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 250 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(condition(), "Gave up waiting.");
    }

    // Where a control's middle is on the window, once the window has drawn, so the pointer finds it there.
    private static Point Centre(Control control, Window window)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
    }

    [AvaloniaFact]
    public async Task A_template_gets_a_back_to_design_which_another_template_can_share_and_the_list_never_shows_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        var front = design.SelectedTemplate!;
        Assert.False(design.HasBack);
        Assert.Equal(BackChoiceKind.None, design.SelectedBack!.Kind);

        // New back: the canvas turns to it, empty, and the templates list still shows only the fronts.
        design.SelectedBack = design.BackChoices.Single(c => c.Kind == BackChoiceKind.New);
        Dispatcher.UIThread.RunJobs();
        var back = vm.Project!.Document.Current.FindTemplate(front.Id)!.Back!.Value;
        Assert.True(design.IsShowingBack);
        Assert.Equal(back, design.Session!.TemplateId);
        Assert.Equal(Wording.Format(Strings.Design_BackName, "Frame"), design.SelectedBack!.Label);
        Assert.Equal([front.Id], design.Templates.Select(t => t.Id));
        DrawRectangle(design, 10, 10, 60, 60);
        Assert.Single(vm.Project.Document.Current.FindTemplate(back)!.Layers);
        Assert.Empty(vm.Project.Document.Current.FindTemplate(front.Id)!.Layers);

        // Front again; a second template, with no back, shares the first one's.
        design.ShowFrontCommand.Execute(null);
        Assert.Equal(front.Id, design.Session!.TemplateId);
        dialogs.Prompts.Enqueue("Spell frame");
        await design.NewTemplateCommand.ExecuteAsync(null);
        Assert.False(design.HasBack);
        Assert.Equal(BackChoiceKind.None, design.SelectedBack!.Kind);
        design.SelectedBack = design.BackChoices.Single(c => c.Id == back);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(back, vm.Project.Document.Current.FindTemplate(design.SelectedTemplate!.Id)!.Back);

        // No back for the first: the shared back stays for the second.
        design.SelectedTemplate = design.Templates.Single(t => t.Id == front.Id);
        design.SelectedBack = design.BackChoices.Single(c => c.Kind == BackChoiceKind.None);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vm.Project.Document.Current.FindTemplate(back));
        Assert.Null(vm.Project.Document.Current.FindTemplate(front.Id)!.Back);
        Assert.Equal(2, design.Templates.Count);
        await CloseAsync(window);
    }

    private static async Task<DesignViewModel> WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        return vm.Project.Design;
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
