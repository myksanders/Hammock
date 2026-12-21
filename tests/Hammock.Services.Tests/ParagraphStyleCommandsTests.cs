using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class ParagraphStyleCommandsTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly ParagraphStyleCommands _c;

    public ParagraphStyleCommandsTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _c = new ParagraphStyleCommands(_s.Document);
    }

    private Project P => _s.Document.Current;

    private TextParagraph Title => ((TextLayer)P.Templates[_t.Template.Id].FindLayer(_t.Title.Id)!).Paragraphs[0];

    [Fact]
    public void A_style_made_from_a_paragraph_has_its_look_and_links_it_in_one_undo_step()
    {
        var id = _c.NewFromParagraph(_t.Template.Id, _t.Title.Id, 0, "Title");

        var style = P.FindParagraphStyle(id)!;
        Assert.Equal("Title", style.Name);
        Assert.Equal(Title.Style, style.Style);
        Assert.Equal(id, Title.Linked);
        Assert.Equal(EditLabels.AddParagraphStyle, _s.Document.UndoLabel);

        _s.Document.Undo();
        Assert.Empty(P.ParagraphStyles);
        Assert.Null(Title.Linked);
    }

    [Fact]
    public void A_new_style_gets_a_free_name()
    {
        _c.NewFromParagraph(_t.Template.Id, _t.Title.Id, 0, "Rules");
        var second = _c.NewFromParagraph(_t.Template.Id, _t.Title.Id, 0, "rules");

        Assert.Equal("rules 2", P.FindParagraphStyle(second)!.Name);
    }

    [Fact]
    public void Redefining_a_style_changes_every_paragraph_linked_to_it_and_no_other()
    {
        var id = _c.NewFromParagraph(_t.Template.Id, _t.Title.Id, 0, "Title");
        var other = TextLayer.Create("Other", Length.Zero, Length.Zero, Length.Millimetre(10), Length.Millimetre(10), [new LiteralText("x")]);
        _s.Document.Edit("Add", t => t.UpdateTemplate(_t.Template.Id, x => x.AddLayer(other)));

        _c.Redefine(EditLabels.FontSize, id, s => s with { Size = Length.Point(21) });

        Assert.Equal(Length.Point(21), P.FindParagraphStyle(id)!.Style.Size);
        Assert.Equal(Length.Point(21), Title.Style.Size);
        Assert.Equal(id, Title.Linked);
        Assert.Equal(TextStyle.Default.Size, ((TextLayer)P.Templates[_t.Template.Id].FindLayer(other.Id)!).Paragraphs[0].Style.Size);
        Assert.Equal(EditLabels.FontSize, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_deleted_styles_paragraphs_keep_its_look()
    {
        var id = _c.NewFromParagraph(_t.Template.Id, _t.Title.Id, 0, "Title");
        _c.Redefine(EditLabels.FontSize, id, s => s with { Size = Length.Point(21) });
        _c.Rename(id, " Heading ");
        Assert.Equal("Heading", P.FindParagraphStyle(id)!.Name);

        _c.Delete(id);

        Assert.Empty(P.ParagraphStyles);
        Assert.Null(Title.Linked);
        Assert.Equal(Length.Point(21), Title.Style.Size);
    }
}
