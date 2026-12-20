using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model;

/// <summary>
/// A named group of cards, such as a release or expansion, with the size its cards are printed at.
/// Its cards are drawn with <see cref="Template"/>, unless one of <see cref="TemplateRules"/> matches a card
/// first (e.g. Type is Attack → the Attack template). A set without a template has nothing to draw yet.
/// </summary>
public sealed record CardSet(SetId Id, string Name, PhysicalSize CardSize, TemplateId? Template = null, ValueList<TemplateRule> TemplateRules = default)
{
    public static CardSet Create(string name, PhysicalSize? cardSize = null) => new(SetId.New(), name, cardSize ?? PhysicalSize.Cards.Poker);

    /// <summary>The template a card of this set is drawn with, or null when the set has none for it.</summary>
    public TemplateId? TemplateFor(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        foreach (var rule in TemplateRules)
        {
            if (rule.When.Matches(card))
            {
                return rule.Template;
            }
        }

        return Template;
    }

    /// <summary>Every template this set refers to.</summary>
    public IEnumerable<TemplateId> Templates =>
        (Template is { } t ? [t] : Enumerable.Empty<TemplateId>()).Concat(TemplateRules.Select(r => r.Template));
}
