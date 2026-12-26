using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>A template for each kind of card (ADR 0054): choosing them, going from card to template, copying between them.</summary>
public sealed class TemplatesForCardsTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Used_for_gives_a_kind_of_card_its_own_copy_of_the_template_in_one_undo_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        Draw(design);
        Assert.Equal("3 cards · Every card", design.Templates.Single().Use);

        await SpellFrameAsync(design, dialogs, use =>
        {
            Assert.Equal("Type", use.ChooseBy!.Label);
            Assert.Equal(["2 cards", "1 card"], use.Values.Select(v => v.Count));
            Assert.Equal("3 cards", use.EveryOther.Count);
        });

        Assert.Equal(["Spell", "Unit frame"], design.Templates.Select(t => t.Name));
        Assert.Equal(["1 card · Type is Spell", "2 cards · Every other card"], design.Templates.Select(t => t.Use));
        var project = vm.Project!.Document.Current;
        Assert.Single(project.Templates[design.Templates[0].Id].Layers); // a copy, with what was on it

        vm.UndoCommand.Execute(null);
        Assert.Equal("Unit frame", design.Templates.Single().Name);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task An_exception_comes_before_the_kinds_and_cards_are_counted_once()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        dialogs.Templates = use =>
        {
            Assert.Equal(["2 cards", "1 card", "2 cards"], [.. use.Values.Select(v => v.Count), use.EveryOther.Count]);
            use.AddExceptionCommand.Execute(null);
            var exception = use.Exceptions.Single();
            Assert.Equal(Strings.Templates_NeedsTemplate, exception.Missing);
            Assert.True(exception.SetClause(0, new Clause(Field(vm, "Name").Id, Test.Is, [new TextValue("Card 1")])));
            exception.Choice = exception.Choices.Single(c => c.Kind == TemplateOptionKind.NewCopy);
            Assert.Null(exception.Missing);
            Assert.Equal("1 card", exception.Count);
            Assert.Equal(["2 cards", "0 cards", "2 cards"], [.. use.Values.Select(v => v.Count), use.EveryOther.Count]);
            return true;
        };

        await design.ChooseTemplatesCommand.ExecuteAsync(null);

        var set = vm.Project!.Document.Current.Sets[0];
        Assert.Equal(2, set.TemplateRules.Count);
        Assert.Equal("Exception", TemplateNameOf(vm, "Card 1"));
        Assert.Contains("Name is Card 1", design.Templates.Single(t => t.Name == "Exception").Use, StringComparison.Ordinal);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task OK_without_a_change_leaves_nothing_to_undo_and_an_unused_new_copy_isnt_made()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        var before = vm.Project!.Document.Current;
        dialogs.Templates = use =>
        {
            var spell = use.Values[1];
            spell.Choice = spell.Choices.Single(c => c.Kind == TemplateOptionKind.NewCopy);
            spell.Choice = spell.Choices.Single(c => c.Kind == TemplateOptionKind.SameAsOthers);
            return true;
        };

        await design.ChooseTemplatesCommand.ExecuteAsync(null);

        Assert.Same(before, vm.Project.Document.Current);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Selecting_a_card_opens_its_template_and_a_kept_template_can_try_another_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        var grid = vm.Project!.Grid;

        grid.Select([CardNamed(vm, "Card 1")]);
        Assert.Equal("Spell", design.SelectedTemplate!.Name);
        Assert.Equal("Card 1", design.PreviewCard!.Label);
        grid.Select([CardNamed(vm, "Card 0")]);
        Assert.Equal("Unit frame", design.SelectedTemplate!.Name);

        // The others say what they use, and don't take a kept template away.
        design.KeepsTemplate = true;
        Assert.Equal(["uses Spell", null, null], design.PreviewCards.Select(p => p.Uses));
        design.PreviewCard = design.PreviewCards[0];
        Assert.Equal("Unit frame", design.SelectedTemplate!.Name);
        Assert.Equal([CardNamed(vm, "Card 1")], grid.Selection);

        // Choosing a template in the list shows it with a card of its own.
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Unit frame");
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Spell");
        Assert.Equal("Card 1", design.PreviewCard!.Label);
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Unit frame");
        Assert.Null(design.PreviewCard!.Uses);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_a_card_in_preview_with_opens_its_template_from_the_list_or_with_the_wheel()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        vm.Project!.Grid.Select([CardNamed(vm, "Card 0")]);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PreviewPicker");
        (string, string, string) Shown() => (design.SelectedTemplate!.Name, design.PreviewCard!.Label, ((PreviewCard)picker.SelectedItem!).Label);

        picker.SelectedItem = design.PreviewCards.Single(p => p.Label == "Card 1");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("Spell", "Card 1", "Card 1"), Shown());
        Assert.Equal(design.SelectedTemplate!.Id, design.Session!.TemplateId);
        Assert.Null(design.PreviewCard!.Uses);
        Assert.Equal([CardNamed(vm, "Card 1")], vm.Project.Grid.Selection);

        // The list keeps its order, so the wheel walks through every card and back.
        var order = design.PreviewCards.Select(p => p.Label).ToList();
        picker.Focus();
        var over = picker.TranslatePoint(new Point(20, 10), window)!.Value;
        var walked = new List<string> { design.PreviewCard.Label };
        foreach (var turn in new[] { -1, -1, 1, 1 })
        {
            window.MouseWheel(over, new Vector(0, turn));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(design.PreviewCard!.Label, ((PreviewCard)picker.SelectedItem!).Label);
            Assert.Null(design.PreviewCard.Uses);
            walked.Add(design.PreviewCard.Label);
        }

        Assert.Equal(["Card 1", "Card 0", "Card 2", "Card 0", "Card 1"], walked);
        Assert.Equal(order, design.PreviewCards.Select(p => p.Label));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_template_no_card_uses_yet_stays_open_whichever_card_it_is_tried_with()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        dialogs.Prompts.Enqueue("Draft");
        await design.NewTemplateCommand.ExecuteAsync(null);
        Assert.Equal("Draft", design.SelectedTemplate!.Name);
        Assert.False(design.CanKeepTemplate);

        design.PreviewCard = design.PreviewCards.Single(p => p.Label == "Card 2");

        Assert.Equal(("Draft", "Card 2"), (design.SelectedTemplate!.Name, design.PreviewCard!.Label));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Giving_the_shown_card_another_type_opens_that_types_template()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        var card = CardNamed(vm, "Card 0");
        vm.Project!.Grid.Select([card]);

        vm.Project.Session.Commands.SetValue(card, Field(vm, "Type").Id, new ChoiceValue("Spell"));

        Assert.Equal("Spell", design.SelectedTemplate!.Name);
        Assert.Equal("Card 0", design.PreviewCard!.Label);
        Assert.Equal(design.SelectedTemplate.Id, design.Session!.TemplateId);
        vm.UndoCommand.Execute(null);
        Assert.Equal("Unit frame", design.SelectedTemplate!.Name);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Open_in_design_shows_the_cards_template_even_after_another_was_tried()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        vm.Project!.Grid.Select([CardNamed(vm, "Card 0")]);
        design.KeepsTemplate = true;
        design.PreviewCard = design.PreviewCards.Single(p => p.Label == "Card 1");
        Assert.Equal("Unit frame", design.SelectedTemplate!.Name);
        vm.Mode = 0;

        vm.Project.OpenInDesignCommand.Execute(null);

        Assert.Equal(1, vm.Mode);
        Assert.Equal(("Spell", "Card 1"), (design.SelectedTemplate!.Name, design.PreviewCard!.Label));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Layers_copied_in_one_template_paste_in_place_into_another_with_the_keyboard()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        dialogs.Prompts.Enqueue("Spell frame");
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Unit frame");
        Draw(design);
        var original = design.Session!.Template.Layers.Single();
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.False(design.CanPaste);
        window.GetVisualDescendants().OfType<DesignView>().Single().FindControl<Control>("Canvas")!.Focus();

        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Spell frame");
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<DesignView>().Single().FindControl<Control>("Canvas")!.Focus();
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);

        var pasted = design.Session!.Template.Layers.Single();
        Assert.Equal(original.Transform, pasted.Transform);
        Assert.NotEqual(original.Id, pasted.Id);
        Assert.Equal([pasted.Id], design.Session.Selection);

        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);
        Assert.Empty(design.Session.Template.Layers);
        Assert.True(design.CanPaste);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_new_template_can_start_as_a_copy_and_takes_its_name_until_another_is_typed()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        Draw(design);
        dialogs.NewTemplate = asked =>
        {
            asked.Start = asked.Starts[1];
            Assert.StartsWith("Unit frame", asked.Name, StringComparison.Ordinal);
            Assert.True(asked.CanCreate);
            asked.Name = "Relic";
            asked.Start = asked.Starts[0];
            asked.Start = asked.Starts[1];
            Assert.Equal("Relic", asked.Name);
            return true;
        };

        await design.NewTemplateCommand.ExecuteAsync(null);

        Assert.Equal("Relic", design.SelectedTemplate!.Name);
        Assert.Equal(Strings.Templates_NotUsed, design.SelectedTemplate.Use);
        Assert.Single(design.Session!.Template.Layers);
        Assert.Equal("Unit frame", TemplateNameOf(vm, "Card 0"));

        design.DuplicateTemplateCommand.Execute(null);
        Assert.Equal(3, design.Templates.Count);
        Assert.StartsWith("Relic", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Sideways_turns_the_shown_side_and_fits_it_in_view()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Location");
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var size = design.Session!.Template.Size;

        design.TurnTemplateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(design.IsSideways);
        Assert.Equal(new PhysicalSize(size.Height, size.Width), design.Session.Template.Size);
        var canvas = window.GetVisualDescendants().OfType<Hammock.App.Controls.CardCanvas>().First(c => c.Name == "Canvas");
        Assert.True(size.Height.Points * canvas.Zoom <= canvas.Bounds.Width);
        design.TurnTemplateCommand.Execute(null);
        Assert.False(design.IsSideways);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_set_with_a_sideways_template_exports_pictures_of_both_shapes()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Spell");
        design.TurnTemplateCommand.Execute(null);
        var folder = _temp.Sub("out");
        Directory.CreateDirectory(folder);
        dialogs.Folders.Enqueue(folder);
        dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "100";
            export.WithBleed = false;
            Assert.Contains("249 × 347 px or 347 × 249 px", export.SizeText.Replace("347 × 249 px or 249 × 347 px", "249 × 347 px or 347 × 249 px", StringComparison.Ordinal), StringComparison.Ordinal);
            await export.ExportCommand.ExecuteAsync(null);
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        foreach (var (card, size) in new[] { ("Card 0", (249, 347)), ("Card 1", (347, 249)), ("Card 2", (249, 347)) })
        {
            using var picture = SkiaSharp.SKBitmap.Decode(Path.Combine(folder, card + ".png"));
            Assert.Equal(size, (picture.Width, picture.Height));
        }

        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Deleting_a_template_says_what_happens_to_its_cards()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await FirstTemplateAsync(vm, dialogs, "Unit frame");
        await SpellFrameAsync(design, dialogs);
        design.SelectedTemplate = design.Templates.Single(t => t.Name == "Spell");
        dialogs.Choices.Enqueue(0);

        await design.DeleteTemplateCommand.ExecuteAsync(null);

        Assert.Contains(dialogs.Messages, m => m.Contains("1 card drawn with it will use the set's other templates.", StringComparison.Ordinal));
        Assert.Equal("Unit frame", TemplateNameOf(vm, "Card 1"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_window_shows_the_kinds_and_changes_nothing_until_ok()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await FirstTemplateAsync(vm, dialogs, "Unit frame");
        var project = vm.Project!.Document.Current;
        var model = new TemplateUseViewModel(project, project.Sets[0]);
        var shown = new TemplateUseWindow { DataContext = model };
        shown.Show();
        Dispatcher.UIThread.RunJobs();

        var lists = shown.FindControl<ItemsControl>("ValueList")!.GetVisualDescendants().OfType<ComboBox>().ToList();
        Assert.Equal(2, lists.Count);
        lists[1].SelectedIndex = lists[1].ItemCount - 1; // New copy of Unit frame
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Spell (new)", ((TemplateOption)lists[1].SelectedItem!).Label);
        Assert.Equal("Spell", model.Copies.Single().Name);
        shown.FindControl<Button>("AddExceptionButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(shown.GetVisualDescendants().OfType<ClauseEditor>());

        shown.Close();
        Assert.Same(project, vm.Project.Document.Current);
        await CloseAsync(window);
    }

    private static FieldDef Field(MainWindowViewModel vm, string name) => vm.Project!.Document.Current.Schema.Fields.Single(f => f.Name == name);

    private static CardId CardNamed(MainWindowViewModel vm, string name) =>
        vm.Project!.Document.Current.Cards.Values.Single(c => c.Get(Field(vm, "Name").Id) == new TextValue(name)).Id;

    private static string? TemplateNameOf(MainWindowViewModel vm, string card)
    {
        var project = vm.Project!.Document.Current;
        return project.Sets[0].TemplateFor(project.Cards[CardNamed(vm, card)]) is { } id ? project.Templates[id].Name : null;
    }

    // Spells get a copy of the template every card has, by the Used for… window.
    private static async Task SpellFrameAsync(DesignViewModel design, FakeDialogs dialogs, Action<TemplateUseViewModel>? look = null)
    {
        dialogs.Templates = use =>
        {
            look?.Invoke(use);
            var spell = use.Values.Single(v => v.Label == "Spell");
            spell.Choice = spell.Choices.Single(c => c.Kind == TemplateOptionKind.NewCopy);
            return true;
        };
        await design.ChooseTemplatesCommand.ExecuteAsync(null);
    }

    private static async Task<DesignViewModel> FirstTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs, string name)
    {
        dialogs.Prompts.Enqueue(name);
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        return vm.Project.Design;
    }

    private static void Draw(DesignViewModel design)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(10, 10), default, 1);
        design.Session!.DragTo(new PointD(40, 40), default, 1);
        design.Session.Release();
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm, FakeDialogs Dialogs)> OpenAsync()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new Hammock.Services.Projects.RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 3));
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
