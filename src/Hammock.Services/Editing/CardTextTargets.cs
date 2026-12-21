using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>
/// What a double-click on a card's text frame edits (Phase 3 step 6): <see cref="Field"/>, the card's field that the
/// clicked paragraph shows, and <see cref="Fields"/>, every field of the frame that can be edited as text, to switch to.
/// </summary>
public sealed record TextTarget(CardId Card, LayerId Frame, FieldId Field, IReadOnlyList<FieldId> Fields);

/// <summary>Finds the field a click in a text frame edits.</summary>
public static class CardTextTargets
{
    /// <summary>
    /// The field to edit for a click in <paramref name="frame"/> of <paramref name="template"/> (as drawn for
    /// <paramref name="card"/>), in the <paramref name="shownParagraph"/>-th paragraph drawn. Text and multi-line text
    /// fields can be edited in place; the clicked paragraph's first one is chosen, or else the frame's first. Null when
    /// the frame shows no such field: its words are the template's own, or other kinds of values.
    /// </summary>
    public static TextTarget? At(Project project, Template template, Card card, LayerId frame, int shownParagraph)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(card);
        if (template.FindLayer(frame) is not TextLayer text)
        {
            return null;
        }

        var fields = text.Paragraphs.SelectMany(p => Editable(project, p)).Distinct().ToList();
        if (fields.Count == 0)
        {
            return null;
        }

        var shown = CardEvaluator.ShownParagraphs(text, card);
        var clicked = shownParagraph >= 0 && shownParagraph < shown.Count ? Editable(project, text.Paragraphs[shown[shownParagraph]]).FirstOrDefault() : default;
        return new TextTarget(card.Id, frame, clicked == default ? fields[0] : clicked, fields);
    }

    /// <summary>Whether a field's values can be typed in place on the card.</summary>
    public static bool CanEdit(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Type is FieldType.Text or FieldType.MultilineText;
    }

    private static IEnumerable<FieldId> Editable(Project project, TextParagraph paragraph) =>
        paragraph.Content.OfType<FieldText>()
            .Select(f => project.Schema.Find(f.Field))
            .Where(f => f is not null && CanEdit(f))
            .Select(f => f!.Id);
}
