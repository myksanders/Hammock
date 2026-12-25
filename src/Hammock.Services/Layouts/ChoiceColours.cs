using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Layouts;

/// <summary>
/// Colours to begin with for a field that colours a frame: a swatch named like each of its choices, which is how a choice finds
/// its colour. A choice that names something with a colour, such as Fire or Forest, gets it; the others get one of what is
/// left. They are ordinary swatches, to change like any other.
/// </summary>
public static class ChoiceColours
{
    /// <summary>With more choices than this, colours would no longer tell them apart, and none are made.</summary>
    public const int Most = 12;

    // All dark enough for white lettering, and as far apart as twelve can be. The words are matched against choices, never shown.
    private static readonly (string Colour, string[] Words)[] Palette =
    [
        ("#B5402B", ["fire", "flame", "ember", "red", "lava", "heat"]),
        ("#1E6274", ["water", "tide", "sea", "ocean", "river", "ice", "frost", "cyan", "teal"]),
        ("#2F6B45", ["nature", "forest", "grove", "wood", "plant", "grass", "green", "life", "wild"]),
        ("#59397F", ["magic", "arcane", "psychic", "purple", "violet", "shadow", "dusk", "void", "ghost"]),
        ("#96651C", ["light", "sun", "holy", "gold", "yellow", "order", "sand", "desert", "electric"]),
        ("#3D5296", ["air", "wind", "sky", "storm", "blue", "mind"]),
        ("#9C3B62", ["love", "pink", "fairy", "heart", "chaos"]),
        ("#7A4A34", ["earth", "stone", "rock", "ground", "brown", "beast"]),
        ("#6A6A24", ["poison", "swamp", "bug", "decay", "olive"]),
        ("#51545F", ["dark", "darkness", "night", "death", "black", "metal", "steel", "iron", "machine", "grey", "gray", "neutral", "colourless", "colorless"]),
        ("#2B7A78", ["spirit", "crystal", "jade"]),
        ("#7C2331", ["blood", "war", "dragon", "crimson"]),
    ];

    /// <summary>Swatches for the choices of <paramref name="fields"/> that no swatch in <paramref name="existing"/> is named after.</summary>
    public static IReadOnlyList<Swatch> Missing(IEnumerable<FieldDef> fields, IReadOnlyCollection<Swatch> existing)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(existing);
        var choices = fields.Where(f => f.HasChoices && f.Choices.Count <= Most).SelectMany(f => f.Choices).DistinctBy(c => c.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
        Swatch? Named(string choice) => existing.FirstOrDefault(s => string.Equals(s.Name.Trim(), choice.Trim(), StringComparison.OrdinalIgnoreCase));

        // Only the other choices' colours are taken: a colour the design uses elsewhere is no reason to give Fire another.
        var free = Palette.Select(p => (Colour: RgbColour.FromHex(p.Colour), p.Words)).Where(p => !choices.Select(Named).Any(s => s?.Colour == p.Colour)).ToList();
        var wanting = choices.Where(c => Named(c) is null).ToList();
        var given = new Dictionary<string, RgbColour>();
        void Give(string choice, int at)
        {
            if (at >= 0)
            {
                given[choice] = free[at].Colour;
                free.RemoveAt(at);
            }
        }

        foreach (var choice in wanting)
        {
            var words = choice.ToLowerInvariant().Split([' ', '-', '/', '&'], StringSplitOptions.RemoveEmptyEntries);
            Give(choice, free.FindIndex(p => p.Words.Intersect(words).Any()));
        }

        foreach (var choice in wanting.Where(c => !given.ContainsKey(c)))
        {
            Give(choice, free.Count > 0 ? 0 : -1);
        }

        return [.. wanting.Where(given.ContainsKey).Select(c => Swatch.Create(c, given[c]))];
    }
}
