using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Phase 3 step 6: editing a card's text in place, on the Design canvas and in the card window.</summary>
public sealed class CardTextEditingTests : IDisposable
{
    // The frame drawn by WithTemplateAsync, in card points: double-clicks land in its middle.
    private static readonly PointD InFrame = new(80, 25);

    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Typing_redraws_the_card_and_finishing_is_one_undoable_edit()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var design = project.Design;
        var card = design.PreviewCard!.Id;
        var (name, rules) = (Field(project, "Name"), Field(project, "Rules"));
        var before = project.Document.Current.Cards[card];
        var undoable = project.Document.CanUndo;

        Assert.True(design.EditTextAt(InFrame));
        var editor = design.TextEditor!;
        Assert.Equal(name, editor.Field.Id);
        Assert.Equal([name, rules], editor.Fields.Select(f => f.Id));
        Assert.True(editor.HasChoice);
        Assert.False(editor.IsMultiline);
        Assert.Equal(Text(before, name), editor.Text);

        // As typed, the card shows it, Markdown and all; the card data doesn't change until it's finished.
        editor.Text = "**Brave** goblin";
        Assert.Contains("Brave goblin", Plain(design.Drawing!), StringComparison.Ordinal);
        Assert.Equal(before, project.Document.Current.Cards[card]);

        editor.Finish();
        Assert.Null(design.TextEditor);
        Assert.Equal("**Brave** goblin", Text(project.Document.Current.Cards[card], name));
        Assert.True(project.Document.CanUndo);
        project.Document.Undo();
        Assert.Equal(before, project.Document.Current.Cards[card]);
        Assert.Equal(undoable, project.Document.CanUndo);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Cancelling_changes_nothing_and_another_field_can_be_chosen()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var design = project.Design;
        var card = design.PreviewCard!.Id;
        var (name, rules) = (Field(project, "Name"), Field(project, "Rules"));
        var before = project.Document.Current.Cards[card];

        Assert.True(design.EditTextAt(InFrame));
        design.TextEditor!.Text = "Typed, then thought better of";
        design.TextEditor.Cancel();
        Assert.Null(design.TextEditor);
        Assert.Equal(before, project.Document.Current.Cards[card]);
        Assert.DoesNotContain("thought better", Plain(design.Drawing!), StringComparison.Ordinal);

        // Switching to the rules keeps what was typed in the name, and shows the rules as stored.
        Assert.True(design.EditTextAt(InFrame));
        var editor = design.TextEditor!;
        editor.Text = "Renamed";
        editor.Field = editor.Fields.Single(f => f.Id == rules);
        Assert.Equal("Renamed", Text(project.Document.Current.Cards[card], name));
        Assert.Equal(Text(before, rules) ?? string.Empty, editor.Text);
        Assert.True(editor.IsMultiline);
        editor.Text = "Draw a card.\nThen another.";
        editor.Finish();
        Assert.Equal("Draw a card.\nThen another.", Text(project.Document.Current.Cards[card], rules));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Enter_starts_a_paragraph_and_Shift_Enter_breaks_the_line_inside_one()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var design = project.Design;
        var card = design.PreviewCard!.Id;
        var rules = Field(project, "Rules");

        Assert.True(design.EditTextAt(InFrame));
        design.TextEditor!.Field = design.TextEditor.Fields.Single(f => f.Id == rules);
        design.TextEditor.Text = string.Empty;
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        var words = window.GetVisualDescendants().OfType<CardTextBox>().Single(b => b.IsEffectivelyVisible).WordsBox;
        words.Focus();
        window.KeyTextInput("Draw a card.");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        window.KeyTextInput("Then another.");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyTextInput("- Or discard.");
        Dispatcher.UIThread.RunJobs();

        // Each with the line end the box types, as Enter does: on Windows, a return and a line feed.
        Assert.Equal("Draw a card.\\\nThen another.\n- Or discard.", design.TextEditor!.Text.ReplaceLineEndings("\n"));
        var drawn = design.Drawing!.Ops.OfType<TextOp>().Single().Paragraphs;
        Assert.Equal(2, drawn.Count);
        Assert.EndsWith("Draw a card.\nThen another.", drawn[0].Content.Plain, StringComparison.Ordinal);
        Assert.Equal(("Or discard.", true, true), (drawn[1].Content.Plain, drawn[1].Continues, drawn[1].Bulleted));

        design.TextEditor.Finish();
        Assert.Equal("Draw a card.\\\nThen another.\n- Or discard.", Text(project.Document.Current.Cards[card], rules)!.ReplaceLineEndings("\n"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_Text_panel_sets_the_space_between_paragraphs_and_the_bullets_look_each_undoable()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var design = vm.Project!.Design;
        var text = design.Text;
        TextStyle Style() => ((TextLayer)design.Session!.Template.Layers.OfType<TextLayer>().Single()).Paragraphs[0].Style;
        Assert.Equal(("0 pt", "•", ""), (text.SpaceBetween, text.Bullet, text.BulletIndent));

        text.SpaceBetween = "3";
        text.CommitSpaceBetween();
        text.Bullet = " ▸ ";
        text.CommitBullet();
        text.BulletIndent = "12";
        text.CommitBulletIndent();
        Assert.Equal((3.0, "▸", 12.0), (Style().SpaceBetween.Points, Style().Bullet, Style().BulletIndent!.Value.Points));
        Assert.Equal("12 pt", text.BulletIndent);

        // Left empty, the indent is automatic again and the round bullet comes back; a negative indent isn't taken.
        text.BulletIndent = "-4";
        text.CommitBulletIndent();
        Assert.Equal("12 pt", text.BulletIndent);
        text.BulletIndent = "";
        text.CommitBulletIndent();
        text.Bullet = "  ";
        text.CommitBullet();
        Assert.Equal((TextStyle.DefaultBullet, (Length?)null), (Style().Bullet, Style().BulletIndent));

        vm.Project.Document.Undo();
        vm.Project.Document.Undo();
        Assert.Equal(("▸", 12.0), (Style().Bullet, Style().BulletIndent!.Value.Points));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Text_of_the_templates_own_says_why_it_cant_be_typed_in()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, "Fixed words");
        var design = vm.Project!.Design;

        Assert.False(design.EditTextAt(InFrame));
        Assert.Null(design.TextEditor);
        Assert.Equal(Hammock.App.Resources.Strings.CardText_NothingToType, vm.Message);

        // Nowhere near a frame: nothing happens.
        Assert.False(design.EditTextAt(new PointD(170, 230)));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_gallery_card_opens_large_and_its_text_is_edited_there()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var gallery = project.Gallery;
        var name = Field(project, "Name");
        CardWindowViewModel? shown = null;
        dialogs.Card = card =>
        {
            shown = card;
            Assert.Equal(gallery.Items[1].Id, card.Card);
            Assert.NotNull(card.Drawing);
            Assert.False(card.CannotShow);

            Assert.True(card.EditTextAt(InFrame));
            card.TextEditor!.Text = "Edited in the window";
            Assert.Contains("Edited in the window", Plain(card.Drawing!), StringComparison.Ordinal);
            card.TextEditor.Finish();
            Assert.Equal("Edited in the window", Text(project.Document.Current.Cards[card.Card], name));

            // Next and Previous follow the gallery.
            Assert.True(card.PreviousCommand.CanExecute(null));
            card.NextCommand.Execute(null);
            Assert.Equal(gallery.Items[2].Id, card.Card);
            Assert.False(card.NextCommand.CanExecute(null));
            return Task.CompletedTask;
        };

        await gallery.OpenCommand.ExecuteAsync(gallery.Items[1]);

        Assert.Contains(nameof(IDialogs.ShowCardAsync), dialogs.Asked);
        Assert.NotNull(shown);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_card_window_closes_when_its_card_is_deleted()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var id = project.Gallery.Items[0].Id;
        using var card = new CardWindowViewModel(project, id, [id]);
        var gone = false;
        card.Gone += (_, _) => gone = true;

        project.Session.Commands.DeleteCards([id]);

        Assert.True(gone);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_card_window_draws_its_card_with_text_that_can_be_double_clicked()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var id = project.Gallery.Items[0].Id;
        var card = new CardWindow { DataContext = new CardWindowViewModel(project, id, [id]) };
        card.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(card.FindControl<Controls.CardCanvas>("Canvas")!.Drawing);
        Assert.False(card.FindControl<CardTextBox>("TextEditBox")!.IsEffectivelyVisible);
        card.Close();
        ((CardWindowViewModel)card.DataContext!).Dispose();
        await CloseAsync(window);
    }

    private static FieldId Field(ProjectViewModel project, string name) => project.Document.Current.Schema.FindByName(name)!.Id;

    private static string? Text(Card card, FieldId field) => (card.Get(field) as TextValue)?.Text;

    private static string Plain(DisplayList drawing) =>
        string.Join("\n", drawing.Ops.OfType<TextOp>().SelectMany(t => t.Paragraphs).Select(p => p.Content.Plain));

    private static async Task WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs, string words = "{Name} {Rules}")
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Text);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(150, 40), default, 1);
        session.Release();
        design.Text.Words = words;
        design.Text.CommitWords();
        design.UseToolCommand.Execute(DesignTool.Select);
        Dispatcher.UIThread.RunJobs();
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
