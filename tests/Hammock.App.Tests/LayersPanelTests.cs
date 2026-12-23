using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The layers panel (ADR 0027): folders, renaming, copying, deleting, dragging and Show only when.</summary>
public sealed class LayersPanelTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task A_new_folder_takes_the_selected_layers_and_closes_to_hide_them_in_the_panel()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, 10, 10, 40, 40);
        Draw(design, 60, 60, 90, 90);
        design.SelectLayers(design.Layers.Select(r => r.Id));

        design.NewFolderCommand.Execute(null);

        var folder = Assert.IsType<GroupLayer>(design.Session!.Template.Layers.Single());
        Assert.True(folder.IsFolder);
        Assert.Equal(Strings.Layer_Folder, folder.Name);
        Assert.Equal([0, 1, 1], design.Layers.Select(r => r.Depth));
        Assert.True(design.Layers[0].IsContainer);
        Assert.Equal("Icon.Folder", design.Layers[0].Kind);

        design.Layers[0].ToggleExpandedCommand.Execute(null);
        Assert.Single(design.Layers);
        design.Layers[0].ToggleExpandedCommand.Execute(null);
        Assert.Equal(3, design.Layers.Count);

        // A click on the canvas picks the layer inside the folder, not the folder.
        design.SelectLayers([]);
        Click(design, 20, 20);
        Assert.Equal([folder.Layers[0].Id], design.Session.Selection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Hiding_or_locking_a_folder_shows_its_layers_faintly_and_keeps_clicks_off_them()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, 10, 10, 40, 40);
        design.NewFolderCommand.Execute(null);

        design.Layers[0].ToggleLockedCommand.Execute(null);
        Assert.True(design.Layers[1].LockedByFolder);
        design.SelectLayers([]);
        Click(design, 20, 20);
        Assert.Empty(design.Session!.Selection);

        design.Layers[0].ToggleLockedCommand.Execute(null);
        design.Layers[0].ToggleVisibleCommand.Execute(null);
        Assert.True(design.Layers[1].HiddenByFolder);
        Assert.True(design.Layers[1].Dimmed);
        Assert.True(design.Layers[1].Visible);
        Assert.Empty(design.Drawing!.Ops);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_delete_button_at_the_foot_of_the_panel_deletes_the_selected_layers_and_undo_brings_them_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Draw(design, 60, 60, 90, 90);
        Dispatcher.UIThread.RunJobs();
        var bottom = design.Layers[1];
        design.SelectLayers([bottom.Id]);
        Dispatcher.UIThread.RunJobs();

        // Rows have no delete button of their own: the panel has one, at its foot.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.DataContext is LayerRow && b.Command == design.DeleteSelectionCommand);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DeleteLayersButton");
        var at = Centre(button, window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(design.Layers);
        Assert.DoesNotContain(design.Layers, r => r.Id == bottom.Id);
        vm.UndoCommand.Execute(null);
        Assert.Equal(2, design.Layers.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_layer_selected_on_the_canvas_inside_a_closed_folder_opens_it_and_shows_its_row_selected()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Draw(design, 60, 60, 90, 90);
        design.SelectLayers(design.Layers.Select(r => r.Id));
        design.GroupCommand.Execute(null);
        design.SelectLayers(design.Layers.Select(r => r.Id));
        design.NewFolderCommand.Execute(null);
        var folder = design.Layers[0];
        var group = design.Layers[1];
        group.ToggleExpandedCommand.Execute(null);
        folder.ToggleExpandedCommand.Execute(null);
        Assert.Single(design.Layers);
        var inner = ((GroupLayer)((GroupLayer)design.Session!.Template.Layers.Single()).Layers.Single()).Layers[0].Id;

        // As the Direct Selection tool picks a layer inside groups.
        design.Session.Select([inner]);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(4, design.Layers.Count);
        Assert.Equal([inner], design.SelectedLayers.Select(r => r.Id));
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "LayerList");
        Assert.Equal([inner], list.SelectedItems!.OfType<LayerRow>().Select(r => r.Id));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Double_clicking_a_row_renames_the_layer_in_place()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Dispatcher.UIThread.RunJobs();
        var row = design.Layers.Single();
        var name = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.DataContext == row && t.Text == row.Name);

        var at = Centre(name, window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(row.IsRenaming);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.DataContext == row);
        Assert.True(box.IsFocused);
        box.Text = "Border";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Border", design.Session!.Template.Layers.Single().Name);
        Assert.Equal("Border", design.Layers.Single().Name);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Ctrl_d_copies_the_selected_layer_above_itself()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<DesignView>().Single().Focus();

        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, design.Layers.Count);
        Assert.Equal(Wording.Format(Strings.Layer_CopyName, Strings.Layer_Rectangle), design.Layers[0].Name);
        Assert.Equal([design.Layers[0].Id], design.Session!.Selection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_a_row_onto_a_folder_puts_the_layer_inside_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        design.SelectLayers([]);
        design.NewFolderCommand.Execute(null);
        Draw(design, 60, 60, 90, 90);
        Dispatcher.UIThread.RunJobs();
        var shape = design.Layers[0];
        var folder = design.Layers.Single(r => r.IsContainer);
        Assert.Equal(0, shape.Depth);

        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "LayerList");
        var from = Centre(RowItem(list, shape), window);
        var to = Centre(RowItem(list, folder), window);
        window.MouseDown(from, MouseButton.Left);
        for (var i = 1; i <= 8; i++)
        {
            window.MouseMove(from + ((to - from) * i / 8), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(folder.Id, design.Session!.Template.ParentOf(shape.Id)?.Id);
        Assert.Equal(1, design.Layers.Single(r => r.Id == shape.Id).Depth);
        vm.UndoCommand.Execute(null);
        Assert.Null(design.Session.Template.ParentOf(shape.Id));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Show_only_when_hides_a_layer_on_cards_that_do_not_match_and_marks_its_row()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, 10, 10, 40, 40);
        dialogs.ShowWhen = showWhen =>
        {
            showWhen.AddConditionCommand.Execute(null);
            var clause = showWhen.Clauses.Single();
            clause.ChosenField = clause.Fields.Single(f => f.Label == "Type");
            clause.Test = clause.Tests.Single(t => t.Test == Test.Is);
            clause.Value = "Spell";
            Assert.Equal(Wording.Format(Strings.ShowWhen_Matches, 1, 3), showWhen.MatchSummary);
            return true;
        };

        await design.ShowOnlyWhenCommand.ExecuteAsync(null);

        Assert.True(design.Layers.Single().HasShowCondition);
        Assert.Contains("Type", design.Layers.Single().ShowCondition, StringComparison.Ordinal);
        design.PreviewCard = design.PreviewCards[0];
        Assert.Empty(design.Drawing!.Ops);
        design.PreviewCard = design.PreviewCards[1];
        Assert.NotEmpty(design.Drawing!.Ops);

        vm.UndoCommand.Execute(null);
        Assert.False(design.Layers.Single().HasShowCondition);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Every_item_of_the_layer_menu_can_be_chosen()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Draw(design, 60, 60, 90, 90);
        design.SelectLayers([design.Layers[0].Id]);
        Dispatcher.UIThread.RunJobs();

        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "LayerList");
        var menu = list.ContextMenu!;
        menu.Open(list);
        Dispatcher.UIThread.RunJobs();
        Assert.All(menu.Items.OfType<MenuItem>(), item => Assert.NotNull(item.Command));
        menu.Close();
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Double_clicking_a_group_works_inside_it_with_the_rest_faded_and_Esc_steps_back_out()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, 10, 10, 40, 40);
        Draw(design, 60, 60, 90, 90);
        design.SelectLayers(design.Layers.Select(r => r.Id));
        design.GroupCommand.Execute(null);
        Draw(design, 10, 150, 40, 180);
        design.UseToolCommand.Execute(DesignTool.Select);
        var group = ((GroupLayer)design.Session!.Template.Layers[0]).Id;
        var inner = ((GroupLayer)design.Session.Template.Layers[0]).Layers[0].Id;
        Assert.False(design.IsIsolated);
        Assert.Null(design.IsolatedDrawing);

        design.DoubleClickAt(new PointD(20, 20));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(group, design.Session.Isolated);
        Assert.True(design.IsIsolated);
        Assert.Equal([("Frame", false), ("Group", true)], design.IsolationCrumbs.Select(c => (c.Name, c.IsLast)));
        Assert.Equal(2, design.IsolatedDrawing!.Ops.OfType<GroupOp>().Single().Children.Count(c => c is ShapeOp));
        Assert.DoesNotContain(design.IsolatedDrawing.Ops, op => op is ShapeOp); // the rectangle outside isn't drawn over the veil

        // A second double-click goes into the shape; Esc comes back a level, then out.
        design.DoubleClickAt(new PointD(20, 20));
        Assert.Equal(inner, design.Session.Isolated);
        Assert.Equal(["Frame", "Group", "Rectangle"], design.IsolationCrumbs.Select(c => c.Name));
        design.Escape();
        Assert.Equal(group, design.Session.Isolated);
        design.IsolateAtCommand.Execute(design.IsolationCrumbs[0]);
        Assert.False(design.IsIsolated);
        Assert.Null(design.IsolatedDrawing);
        Assert.Equal([group], design.Session.Selection);

        // Double-clicking nothing leaves isolation too.
        design.DoubleClickAt(new PointD(20, 20));
        design.DoubleClickAt(new PointD(150, 230));
        Assert.Null(design.Session.Isolated);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_view_menus_guide_settings_reach_the_canvas_and_are_kept_as_preferences()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<Hammock.App.Controls.CardCanvas>().First(c => c.Name == "Canvas");
        Assert.True(canvas.ShowsRulers);

        vm.ToggleRulersCommand.Execute(null);
        vm.ToggleLockGuidesCommand.Execute(null);
        vm.ToggleGuidesCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.ShowsRulers);
        Assert.True(design.Session!.GuidesLocked);
        Assert.False(design.Session.GuidesShown);
        Assert.Equal((false, false, true), (vm.Preferences.Current.ShowRulers, vm.Preferences.Current.ShowGuides, vm.Preferences.Current.LockGuides));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Each_view_menu_toggle_changes_its_setting_when_clicked_and_ticks_to_match()
    {
        var (window, vm, _) = await OpenAsync();
        Dispatcher.UIThread.RunJobs();
        var view = window.GetLogicalDescendants().OfType<MenuItem>().Single(m => Equals(m.Header, Strings.Menu_View));
        var toggles = view.Items.OfType<MenuItem>().Where(m => m.ToggleType == MenuItemToggleType.CheckBox).ToList();
        Assert.Equal(4, toggles.Count);
        bool[] Settings() => [vm.ShowRulers, vm.ShowGuides, vm.LockGuides, vm.ShowNodeEditor];

        foreach (var (item, k) in toggles.Select((m, k) => (m, k)))
        {
            var before = Settings();
            Assert.Equal(before[k], item.IsChecked);
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            var after = Settings();
            Assert.Equal(!before[k], after[k]);
            Assert.Equal(after[k], item.IsChecked);
            Assert.Equal(before.Where((_, j) => j != k), after.Where((_, j) => j != k));
        }

        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Pressing_a_shapes_point_with_direct_selection_asks_once_to_make_it_a_path()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, 10, 10, 40, 30);
        var first = design.Session!.Selection.Single();
        Draw(design, 50, 10, 80, 30);
        var second = design.Session.Selection.Single();

        dialogs.Choices.Enqueue(2); // Cancel: it stays a rectangle
        Assert.False(await design.ConvertShapeAsync(first));
        Assert.IsType<RectangleLayer>(design.Session.Template.FindLayer(first));

        dialogs.Choices.Enqueue(1); // Convert, and don't ask again
        Assert.True(await design.ConvertShapeAsync(first));
        Assert.IsType<PathLayer>(design.Session.Template.FindLayer(first));
        Assert.False(vm.Preferences.Current.AskBeforeConvertingShapes);

        Assert.True(await design.ConvertShapeAsync(second)); // no question this time
        Assert.Empty(dialogs.Choices);
        Assert.IsType<PathLayer>(design.Session.Template.FindLayer(second));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Create_outlines_turns_a_frame_of_fixed_words_into_paths_and_refuses_one_showing_card_data()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        design.UseToolCommand.Execute(DesignTool.Text);
        design.Session!.Press(new PointD(10, 10), DragKeys.None, 4);
        design.Session.DragTo(new PointD(120, 40), DragKeys.None, 4);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        var frame = design.Session.Selection.Single();
        dialogs.FontFiles.Enqueue([Path.Combine(Repo.Root, "src", "Hammock.App", "Assets", "Fonts", "ChakraPetch-Bold.ttf")]);
        await design.Text.AddFontCommand.ExecuteAsync(null);
        design.Session.SetTextStyle(Hammock.Services.Editing.EditLabels.Font, s => s with { FontFamily = "Chakra Petch", Weight = 700 });
        Dispatcher.UIThread.RunJobs();

        using var before = Picture(vm.Project!, design);

        design.CreateOutlinesCommand.Execute(null);

        Assert.Null(vm.Message);
        using var after = Picture(vm.Project!, design);
        Assert.Equal(before.GetPixelSpan().ToArray(), after.GetPixelSpan().ToArray()); // the outlines look exactly as the words did
        var group = Assert.IsType<GroupLayer>(design.Session.Template.FindLayer(frame));
        var path = Assert.IsType<PathLayer>(Assert.Single(group.Layers)); // "Text", all in black
        Assert.NotEmpty(path.Path.Figures);
        Assert.Equal(new SolidPaint(new CmykColour(0, 0, 0, 100)), path.Fill);

        design.UseToolCommand.Execute(DesignTool.Text);
        design.Session.Press(new PointD(10, 50), DragKeys.None, 4);
        design.Session.DragTo(new PointD(120, 80), DragKeys.None, 4);
        design.Session.Release();
        var data = design.Session.Selection.Single();
        design.Session.SetTextContent([new FieldText(Field(vm, "Name"))]);
        Dispatcher.UIThread.RunJobs();

        design.CreateOutlinesCommand.Execute(null);

        Assert.IsType<TextLayer>(design.Session.Template.FindLayer(data));
        Assert.Equal(Wording.Format(Strings.Outline_ShowsData, "Text"), vm.Message);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_drawn_symbol_opens_alone_on_the_canvas_edits_the_symbol_and_Esc_goes_back_to_the_template()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, 10, 10, 30, 30);
        dialogs.Prompts.Enqueue("Gem");
        await design.Symbols.FromSelectionCommand.ExecuteAsync(null);
        var template = design.Session!.TemplateId;
        var row = design.Symbols.Symbols.Single();
        Assert.True(row.IsDrawn);

        await row.OpenCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(design.IsEditingSymbol);
        Assert.False(design.CanUseCardTools);
        Assert.Equal([design.SelectedTemplate!.Name, Wording.Format(Strings.Isolation_Symbol, "Gem")], design.IsolationCrumbs.Select(c => c.Name));
        Assert.Equal(Length.Millimetre(0), design.Drawing!.Bleed);
        Assert.Single(design.Layers);

        Draw(design, 1, 1, 4, 4); // a second shape, in the symbol
        var symbol = vm.Project!.Document.Current.Symbols.Single();
        Assert.Equal(2, ((DrawnArt)symbol.Art).Layers.Count);
        design.UseToolCommand.Execute(DesignTool.Text);
        Assert.NotEqual(DesignTool.Text, design.Session!.Tool);

        design.Escape();

        Assert.False(design.IsEditingSymbol);
        Assert.Equal(template, design.Session!.TemplateId);
        Assert.Empty(design.IsolationCrumbs);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_picture_symbol_is_replaced_from_a_file_keeping_its_name_and_settings()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        dialogs.GraphicFiles.Enqueue([Png("gem.png", 40, 40)]);
        await design.Symbols.AddFromFilesCommand.ExecuteAsync(null);
        var row = design.Symbols.Symbols.Single();
        vm.Project!.Session.Symbols.SetTint(row.Id, true);
        Assert.True(row.IsPicture);

        dialogs.GraphicFiles.Enqueue([Png("wide gem.png", 80, 40)]);
        await design.Symbols.Symbols.Single().OpenCommand.ExecuteAsync(null);

        var symbol = vm.Project.Document.Current.Symbols.Single();
        Assert.Equal(("gem", true), (symbol.Name, symbol.Tint));
        Assert.Equal(2, symbol.Width / symbol.Height, 6);
        Assert.False(design.IsEditingSymbol);
        await CloseAsync(window);
    }

    private string Png(string name, int width, int height)
    {
        var path = _temp.Sub(name);
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(SkiaSharp.SKColors.Teal);
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [AvaloniaFact]
    public async Task Changing_a_preference_in_the_window_keeps_the_view_menus_settings()
    {
        var (window, vm, _) = await OpenAsync();
        vm.ToggleRulersCommand.Execute(null);
        var preferences = new PreferencesViewModel(vm.Preferences);

        preferences.CheckForUpdates = !preferences.CheckForUpdates;
        preferences.AskBeforeConvertingShapes = false;

        Assert.False(vm.Preferences.Current.ShowRulers);
        Assert.False(vm.Preferences.Current.AskBeforeConvertingShapes);
        await CloseAsync(window);
    }

    private static SkiaSharp.SKBitmap Picture(ProjectViewModel project, DesignViewModel design)
    {
        Dispatcher.UIThread.RunJobs();
        var drawing = design.Drawing!;
        using var image = Hammock.Rendering.SkiaRenderer.Render(drawing, 300, true, project.Prepare(drawing));
        return SkiaSharp.SKBitmap.FromImage(image);
    }

    private static Hammock.Model.FieldId Field(MainWindowViewModel vm, string name) => vm.Project!.Document.Current.Schema.FindByName(name)!.Id;

    private static ListBoxItem RowItem(ListBox list, LayerRow row) => (ListBoxItem)list.ContainerFromItem(row)!;

    private static void Draw(DesignViewModel design, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(x1, y1), DragKeys.None, 4);
        design.Session.DragTo(new PointD(x2, y2), DragKeys.None, 4);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(DesignViewModel design, double x, double y)
    {
        design.Session!.Press(new PointD(x, y), DragKeys.None, 4);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static Point Centre(Control control, Window window)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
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
