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
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The Card data panel (ADR 0027): fields dragged onto layers, clicked into text, inserted at the cursor.</summary>
public sealed class CardDataPanelTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task The_panel_lists_every_field_with_the_preview_cards_value()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        design.PreviewCard = design.PreviewCards[1];

        Assert.Equal(["Name", "Cost", "Type", "Keywords", "Rules", "Rare"], design.CardData.Fields.Select(f => f.Name));
        var type = design.CardData.Fields.Single(f => f.Name == "Type");
        Assert.Equal("Spell", type.Value);
        Assert.True(design.CardData.Fields.Single(f => f.Name == "Rules").IsEmpty);

        design.PreviewCard = design.PreviewCards[0];
        Assert.Equal("Unit", design.CardData.Fields.Single(f => f.Name == "Type").Value);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_choice_field_on_a_shape_offers_its_colours_and_showing_only_for_one_value()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, DesignTool.Rectangle, 10, 10, 60, 60);
        var layer = design.Layers.Single().Id;
        var type = Field(vm, "Type");

        var uses = design.CardData.UsesOn(layer, type, default);

        Assert.Equal(
            [
                Strings.Layer_Rectangle,
                Wording.Format(Strings.CardData_Fill, "Type"),
                Wording.Format(Strings.CardData_Outline, "Type"),
                Wording.Format(Strings.CardData_ShowWhenValue, "Type"),
                Wording.Format(Strings.CardData_ShowWhenIs, "Type"),
            ],
            uses.Select(u => u.Label));
        Assert.Null(uses[0].Command);
        Assert.Equal(["Unit", "Spell"], uses[^1].Children.Select(c => c.Label));

        uses[1].Command!.Execute(null);
        uses[^1].Children[1].Command!.Execute(null);

        var template = design.Session!.Template;
        Assert.Equal(type, template.BindingOf(layer, BoundProperty.Fill));
        Assert.Equal(Condition.Where(Clause.Is(type, new ChoiceValue("Spell"))), template.ShowConditionOf(layer));
        Assert.Equal(Wording.Format(Strings.Data_From, "Type"), design.Bindings.Fill.Label);
        Assert.True(design.Layers.Single().HasShowCondition);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_field_on_a_text_frame_can_be_its_words_and_a_number_its_opacity()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, DesignTool.Text, 10, 10, 120, 40);
        var frame = design.Layers.Single().Id;

        var uses = design.CardData.UsesOn(frame, Field(vm, "Rules"), default);
        uses.Single(u => u.Label == Wording.Format(Strings.CardData_ShowWords, "Rules")).Command!.Execute(null);
        Assert.Equal([new FieldText(Field(vm, "Rules"))], ((TextLayer)design.Session!.Template.FindLayer(frame)!).Paragraphs[0].Content);

        var cost = design.CardData.UsesOn(frame, Field(vm, "Cost"), default);
        Assert.DoesNotContain(cost, u => u.Label == Wording.Format(Strings.CardData_TextColour, "Cost"));
        cost.Single(u => u.Label == Wording.Format(Strings.CardData_Opacity, "Cost")).Command!.Execute(null);
        Assert.Equal(Field(vm, "Cost"), design.Session.Template.BindingOf(frame, BoundProperty.Opacity));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_a_field_onto_an_empty_part_of_the_card_makes_a_text_frame_showing_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "FieldList");
        var canvas = window.GetVisualDescendants().OfType<CardCanvas>().Single();
        var row = design.CardData.Fields.Single(f => f.Name == "Name");

        var from = Centre(list.ContainerFromItem(row)!, window);
        var to = Centre(canvas, window);
        window.MouseDown(from, MouseButton.Left);
        for (var i = 1; i <= 8; i++)
        {
            window.MouseMove(from + ((to - from) * i / 8), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        var frame = Assert.IsType<TextLayer>(design.Session!.Template.Layers.Single());
        Assert.Equal("Name", frame.Name);
        Assert.Equal([new FieldText(row.Id)], frame.Paragraphs[0].Content);
        Assert.Equal([frame.Id], design.Session.Selection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Clicking_a_field_adds_it_to_the_selected_text_frames_words()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        Draw(design, DesignTool.Text, 10, 10, 120, 40);

        design.CardData.InsertCommand.Execute(design.CardData.Fields.Single(f => f.Name == "Cost"));

        Assert.Equal(Strings.Layer_Text + " {Cost}", design.Text.Words);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_field_button_by_the_words_puts_a_field_where_the_cursor_is()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Draw(design, DesignTool.Text, 10, 10, 120, 40);
        design.Text.Words = "Costs  mana";
        design.Text.CommitWords();
        Dispatcher.UIThread.RunJobs();
        var words = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "WordsBox");
        words.CaretIndex = 6;

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InsertFieldButton");
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var menu = window.GetVisualDescendants().OfType<ContextMenu>().LastOrDefault()
            ?? TopLevel.GetTopLevel(button)!.GetVisualDescendants().OfType<ContextMenu>().Last();
        var cost = menu.Items.OfType<MenuItem>().Single(m => (string?)m.Header == "Cost");
        cost.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Costs {Cost} mana", design.Text.Words);
        Assert.Equal([new LiteralText("Costs "), new FieldText(Field(vm, "Cost")), new LiteralText(" mana")],
            ((TextLayer)design.Session!.Template.Layers.Single()).Paragraphs[0].Content);
        await CloseAsync(window);
    }

    private static FieldId Field(MainWindowViewModel vm, string name) => vm.Project!.Document.Current.Schema.FindByName(name)!.Id;

    private static void Draw(DesignViewModel design, DesignTool tool, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(tool);
        design.Session!.Press(new PointD(x1, y1), DragKeys.None, 4);
        design.Session.DragTo(new PointD(x2, y2), DragKeys.None, 4);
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
