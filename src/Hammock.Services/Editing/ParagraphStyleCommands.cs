using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.Services.Editing;

/// <summary>
/// The project's paragraph styles: named looks that paragraphs in any template can share, so changing the style
/// changes them all (ADR 0029). Each change is one undoable edit.
/// </summary>
public sealed class ParagraphStyleCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>A free style name: <paramref name="wanted"/>, or with a number after it.</summary>
    public string FreeName(string wanted)
    {
        var taken = Current.ParagraphStyles.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var trimmed = wanted.Trim();
        if (!taken.Contains(trimmed))
        {
            return trimmed;
        }

        for (var n = 2; ; n++)
        {
            var name = $"{trimmed} {n}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>
    /// Makes a paragraph style from the look of paragraph <paramref name="paragraph"/> of the text frame
    /// <paramref name="frame"/>, and links that paragraph to it, as one edit.
    /// </summary>
    public ParagraphStyleId NewFromParagraph(TemplateId template, LayerId frame, int paragraph, string name)
    {
        var text = Current.FindTemplate(template)?.FindLayer(frame) as TextLayer
            ?? throw new KeyNotFoundException($"Text frame {frame} doesn't exist.");
        var look = text.Paragraphs[paragraph].Style;
        var style = ParagraphStyle.Create(FreeName(name), look);
        Document.Edit(EditLabels.AddParagraphStyle, t =>
        {
            t.AddParagraphStyle(style);
            t.UpdateTemplate(template, x => TemplateEdits.UpdateParagraphs(x, [frame], paragraph, p => p with { Linked = style.Id }));
        });
        return style.Id;
    }

    public void Rename(ParagraphStyleId id, string name) => Change(EditLabels.RenameParagraphStyle, id, s => s with { Name = name.Trim() });

    /// <summary>Changes the style's look, and so every paragraph linked to it, in every template.</summary>
    public void Redefine(string label, ParagraphStyleId id, Func<TextStyle, TextStyle> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var style = Find(id);
        var look = change(style.Style);
        if (!Equals(look, style.Style))
        {
            Document.Edit(label, t => t.UpdateParagraphStyle(style with { Style = look }));
        }
    }

    /// <summary>Deletes the style. Paragraphs linked to it keep its look as their own.</summary>
    public void Delete(ParagraphStyleId id) => Document.Edit(EditLabels.DeleteParagraphStyle, t => t.RemoveParagraphStyle(id));

    private ParagraphStyle Find(ParagraphStyleId id) =>
        Current.FindParagraphStyle(id) ?? throw new KeyNotFoundException($"Paragraph style {id} doesn't exist.");

    private void Change(string label, ParagraphStyleId id, Func<ParagraphStyle, ParagraphStyle> change)
    {
        var style = Find(id);
        Document.Edit(label, t => t.UpdateParagraphStyle(change(style)));
    }
}
