using Hammock.Model;
using Hammock.Model.Printing;

namespace Hammock.Print.Imposition;

/// <summary>Which cards a print setup prints, in order, each as many times as it asks.</summary>
public static class PrintJob
{
    /// <summary>The most copies of one card a setup prints, however large its copies field.</summary>
    public const int MaxCopies = 999;

    /// <summary>
    /// The cards <paramref name="setup"/> prints: its sets (every set when it names none) in the project's order, each
    /// set's cards in their order, those matching its filter, each repeated as often as its copies field says (once when
    /// it has none; a card whose copies field is empty prints once, zero or less not at all).
    /// </summary>
    public static IReadOnlyList<Card> Cards(Project project, PrintSetup setup)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(setup);
        var sets = setup.Sets.IsEmpty ? project.Sets.Select(s => s.Id) : project.Sets.Select(s => s.Id).Where(setup.Sets.Contains);
        var cards = new List<Card>();
        foreach (var set in sets)
        {
            foreach (var card in project.CardsIn(set))
            {
                if (setup.Only is { } only && !only.Matches(card))
                {
                    continue;
                }

                var copies = Copies(card, setup.Copies);
                for (var i = 0; i < copies; i++)
                {
                    cards.Add(card);
                }
            }
        }

        return cards;
    }

    /// <summary>How many copies of <paramref name="card"/> a copies field asks for.</summary>
    public static int Copies(Card card, FieldId? field)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (field is not { } f || card.Get(f) is not { } value)
        {
            return 1;
        }

        return value is NumberValue n ? (int)Math.Clamp(Math.Floor(n.Number), 0, MaxCopies) : 1;
    }
}
