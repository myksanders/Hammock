using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Services.Editing;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Tests;

public sealed class KeywordCommandsTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly KeywordCommands _c;

    public KeywordCommandsTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _c = new KeywordCommands(_s.Document);
    }

    private Project P => _s.Document.Current;

    [Fact]
    public void A_new_keyword_is_bold_reminded_after_its_first_use_and_added_in_one_undo_step()
    {
        var id = _c.Add("Flying");

        var keyword = P.FindKeyword(id)!;
        Assert.Equal(("Flying", CharacterStyle.Bold, ReminderUse.FirstUse, ""), (keyword.Name, keyword.Style, keyword.ShowReminder, keyword.Reminder));
        Assert.Same(keyword, P.FindKeyword("FLYING"));
        Assert.Equal(EditLabels.AddKeyword, _s.Document.UndoLabel);
        Assert.Empty(ProjectValidator.Validate(P));

        _s.Document.Undo();
        Assert.Empty(P.Keywords);
    }

    [Fact]
    public void A_taken_or_unusable_name_gets_a_free_one()
    {
        _c.Add("Flying");

        string NameOfNew(string wanted)
        {
            var id = _c.Add(wanted);
            return P.FindKeyword(id)!.Name;
        }

        Assert.Equal("flying 2", NameOfNew("flying"));
        Assert.Equal("First strike", NameOfNew("  First {strike} "));
        Assert.Equal("Keyword", NameOfNew("{}"));
    }

    [Fact]
    public void A_keyword_cant_be_renamed_to_a_word_another_keyword_uses()
    {
        var flying = _c.Add("Flying");
        _c.SetSpellings(flying, ["flies"]);
        var reach = _c.Add("Reach");

        Assert.False(_c.Rename(reach, "FLIES"));
        Assert.False(_c.Rename(reach, "{Reach}"));
        Assert.Equal("Reach", P.FindKeyword(reach)!.Name);

        Assert.True(_c.Rename(flying, "Flies"));
        Assert.Equal(("Flies", 0), (P.FindKeyword(flying)!.Name, P.FindKeyword(flying)!.Spellings.Count)); // no longer a spelling of itself
    }

    [Fact]
    public void Spellings_leave_out_blanks_repeats_the_name_and_other_keywords_words()
    {
        _c.Add("Reach");
        var flying = _c.Add("Flying");

        var dropped = _c.SetSpellings(flying, ["flies", " ", "FLIES", "flying", "reach", " flew "]);

        Assert.Equal(["flies", "flew"], P.FindKeyword(flying)!.Spellings);
        Assert.Equal(["FLIES", "flying", "reach"], dropped);
        Assert.Equal(EditLabels.KeywordSpellings, _s.Document.UndoLabel);
    }

    [Fact]
    public void Look_reminder_and_when_to_remind_are_each_one_undo_step()
    {
        var id = _c.Add("Flying");

        _c.SetStyle(id, new CharacterStyle(Italic: true));
        _c.SetReminder(id, "  It can't be blocked.  ");
        _c.SetShowReminder(id, ReminderUse.EveryUse);

        var keyword = P.FindKeyword(id)!;
        Assert.Equal((new CharacterStyle(Italic: true), "It can't be blocked.", ReminderUse.EveryUse), (keyword.Style, keyword.Reminder, keyword.ShowReminder));
        Assert.Equal(EditLabels.KeywordShowReminder, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.Equal(EditLabels.KeywordReminder, _s.Document.UndoLabel);
    }

    [Fact]
    public void Setting_what_is_already_set_adds_no_undo_step()
    {
        var id = _c.Add("Flying");

        _c.SetStyle(id, CharacterStyle.Bold);
        _c.SetReminderStyle(CharacterStyle.ItalicText);
        _c.SetReminders(_t.Template.Id, true);

        Assert.Equal(EditLabels.AddKeyword, _s.Document.UndoLabel);
    }

    [Fact]
    public void The_reminder_style_and_a_templates_reminders_can_be_changed()
    {
        _c.SetReminderStyle(new CharacterStyle(Italic: false));
        _c.SetReminders(_t.Template.Id, false);

        Assert.Equal(new CharacterStyle(Italic: false), P.ReminderStyle);
        Assert.False(P.FindTemplate(_t.Template.Id)!.Reminders);
        Assert.Equal(EditLabels.TemplateReminders, _s.Document.UndoLabel);
    }

    [Fact]
    public void Deleting_and_moving_keywords()
    {
        var flying = _c.Add("Flying");
        var reach = _c.Add("Reach");

        _c.Move(reach, 0);
        Assert.Equal([reach, flying], P.Keywords.Select(k => k.Id));

        _c.Delete(flying);
        Assert.Null(P.FindKeyword(flying));
        Assert.Equal(EditLabels.DeleteKeyword, _s.Document.UndoLabel);
    }

    [Fact]
    public void Deleting_a_swatch_keeps_its_colour_in_keywords_and_reminders()
    {
        var gold = Swatch.Create("Gold", new RgbColour(200, 160, 0));
        _s.Document.Edit("Swatch", t => t.AddSwatch(gold));
        var id = _c.Add("Flying");
        _c.SetStyle(id, CharacterStyle.Bold with { Colour = new SwatchColour(gold.Id) });
        _c.SetReminderStyle(CharacterStyle.ItalicText with { Colour = new SwatchColour(gold.Id) });

        new SwatchCommands(_s.Document).Delete(gold.Id);

        Assert.Equal(gold.Colour, P.FindKeyword(id)!.Style.Colour);
        Assert.Equal(gold.Colour, P.ReminderStyle.Colour);
        Assert.Empty(ProjectValidator.Validate(P));
    }

    [Fact]
    public void Glossary_changes_are_changes_and_show_in_snapshot_summaries()
    {
        var before = P;
        _c.Add("Flying");
        Assert.True(ChangeSet.Compare(before, P).KeywordsChanged);
        Assert.True(ChangeSummary.Between(before, P).KeywordsChanged);

        before = P;
        _c.SetReminderStyle(new CharacterStyle(Italic: false));
        Assert.False(ChangeSet.Compare(before, P).IsEmpty);
    }
}
