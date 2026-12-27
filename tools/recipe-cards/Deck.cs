using System.Collections.Immutable;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Persistence;

using LayerLook = Hammock.Model.Templates.LayerLook;

namespace Hammock.RecipeCards;

/// <summary>
/// The deck as a Hammock project: a template for each card's front, with its illustration, the ready-made effect and its name, and one for its
/// back, with the effect's steps wired one to the next.
/// </summary>
internal static class Deck
{
    /// <summary>The project's folder in the repository.</summary>
    public const string Folder = "recipe-cards/project";

    private const string Paper = "#F4F0E6";
    private const string Ink = "#171A2B";

    /// <summary>The field with each card's own number, for the effects that count.</summary>
    public static FieldId Number { get; } = new(Fixed(1, 2));

    /// <summary>The project's files by path, without its fonts: the same each time.</summary>
    public static SortedDictionary<string, byte[]> Files(IReadOnlyList<RecipeCard> cards)
    {
        var project = Make(cards);
        var known = project.Sets.Select(s => s.Id.Value)
            .Concat(project.Schema.Fields.Select(f => f.Id.Value))
            .Concat(project.Cards.Keys.Select(c => c.Value))
            .Concat(project.Templates.Keys.Select(t => t.Value))
            .Concat(project.PrintSetups.Select(p => p.Id.Value));
        var numbers = project.Templates.Keys.ToDictionary(t => $"templates/{t.Value:N}.json", t => (int)(t.Value.ToByteArray(bigEndian: true)[^1] + 0x100));
        return StableIds.In(ProjectWriter.AllFiles(project), known, path => numbers.GetValueOrDefault(path));
    }

    /// <summary>
    /// Writes <paramref name="files"/> over the project in <paramref name="folder"/>: files the deck no longer has go, and its fonts stay.
    /// </summary>
    public static void Write(string folder, IReadOnlyDictionary<string, byte[]> files)
    {
        foreach (var kind in ProjectFormat.ItemFolders.Select(k => Path.Combine(folder, k)).Where(Directory.Exists))
        {
            Directory.Delete(kind, recursive: true);
        }

        foreach (var (path, bytes) in files)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
        }
    }

    // Identities of the deck's own things: a kind, and a number within it. A card's number is its place in the list, so new cards go at the end.
    private static Guid Fixed(int kind, int number) => StableIds.Make(kind, number);

    private static Project Make(IReadOnlyList<RecipeCard> cards)
    {
        var name = FieldDef.Create("Name", FieldType.Text) with { Id = new FieldId(Fixed(1, 1)) };
        var number = FieldDef.Create("Stars", FieldType.Number) with { Id = Number };
        var set = new CardSet(new SetId(Fixed(2, 1)), "Recipe cards", PhysicalSize.Cards.Poker);
        var templates = new List<Template>();
        var rules = new List<TemplateRule>();
        var made = new List<Card>();
        for (var i = 0; i < cards.Count; i++)
        {
            var title = NodeText.Recipe(cards[i].Key);
            var back = Back(cards[i], title + " back") with { Id = new TemplateId(Fixed(4, (2 * i) + 2)) };
            var front = Front(cards[i], title, name.Id) with { Id = new TemplateId(Fixed(4, (2 * i) + 1)), Back = back.Id };
            templates.AddRange([front, back]);
            rules.Add(new TemplateRule(Condition.Where(Clause.Is(name.Id, new TextValue(title))), front.Id));
            Card Real(int id) => new Card(new CardId(Fixed(3, id)), set.Id, ImmutableDictionary<FieldId, FieldValue>.Empty).With(name.Id, new TextValue(title));

            // More cards of one effect come after the deck, so that the next effect's card has the number it would have had.
            made.AddRange(cards[i].Numbers.Count == 0 ? [Real(i + 1)] : cards[i].Numbers.Select((n, j) => Real(j == 0 ? i + 1 : (0x100 * (i + 1)) + j).With(number.Id, new NumberValue(n))));
        }

        PrintSetup Home(int number, string name, PhysicalSize paper) => PrintSetup.Starting[0] with
        {
            Id = new PrintSetupId(Fixed(5, number)),
            Name = name,
            Paper = paper,
            Backs = BackPrinting.LongEdge,
        };

        return new Project(
            "Recipe cards",
            new Schema([name, number]),
            [set with { Template = templates[0].Id, TemplateRules = [.. rules.Skip(1)] }],
            made.ToImmutableSortedDictionary(c => c.Id, c => c)) with
        {
            Templates = templates.ToImmutableSortedDictionary(t => t.Id, t => t),
            Finishes = ProjectFinishes.Default with { Foil = FoilKind.Holographic },
            PrintSetups = [Home(1, "Home, US Letter", PhysicalSize.Papers.Letter), Home(2, "Home, A4", PhysicalSize.Papers.A4)],
        };
    }

    private static Template Front(RecipeCard card, string title, FieldId name)
    {
        var illustration = card.Draw();
        var style = new TextStyle(Draw.Condensed, Length.Point(21), Draw.Colour(card.NameColour), TextAlignment.Left, 1, 800);
        var text = TextLayer.Create("Name", Draw.Mm(5), Draw.Mm(74.5), Draw.Mm(53), Draw.Mm(9.5), [new FieldText(name)], style);
        return Template.Create(title, PhysicalSize.Cards.Poker) with
        {
            Layers = [.. illustration.Layers, text],
            Looks = Looks(illustration, card, step: null),
        };
    }

    private static ValueList<LayerLook> Looks(Illustration illustration, RecipeCard card, string? step)
    {
        var looks = new List<LayerLook>();
        foreach (var (layer, effects) in illustration.Looks)
        {
            var found = All(illustration.Layers).Single(l => l.Name == layer);
            // The card's own effect comes in steps; whatever else has a look has it from the start.
            var own = effects.Any(e => e.Key == card.Key);
            if (step is null || !own || card.Finished == layer)
            {
                looks.Add(new LayerLook(found.Id, Steps.Whole(effects)));
            }
            else if (step != "")
            {
                looks.Add(new LayerLook(found.Id, Steps.Until(effects, card, step)));
            }
        }

        return [.. looks];
    }

    private static IEnumerable<Layer> All(IEnumerable<Layer> layers) => layers.SelectMany(l => l is GroupLayer g ? [l, .. All(g.Layers)] : new[] { l });

    private static Template Back(RecipeCard card, string title)
    {
        // Pictures left and right in turn, each a step lower, as the wire runs down the card. Two stand under each other, larger.
        string[] steps = ["", .. card.Steps];
        const double label = 3.4, left = 5;
        var side = steps.Length switch { 2 => 35, 3 or 4 => 24.4, 5 => 22.4, _ => throw new InvalidOperationException("From two to five pictures.") };
        var right = steps.Length == 2 ? left : 63 - left - side;
        var pitch = (88 - 7.6 - side - label) / (steps.Length - 1);
        (double X, double Y) At(int i) => (i % 2 == 0 ? left : right, 4 + (i * pitch));

        var layers = new List<Layer>(Draw.Ground(Paper));
        var looks = new List<LayerLook>();
        for (var i = 0; i + 1 < steps.Length; i++)
        {
            var (from, to) = (At(i), At(i + 1));
            var (y1, y2) = (from.Y + (side * 0.72), to.Y + (side * 0.28));
            var (x1, x2) = i % 2 == 0 ? (from.X + side, to.X) : (from.X, to.X + side);
            var (bend1, bend2) = ((x1 + x2) / 2, (x1 + x2) / 2);
            if (steps.Length == 2)
            {
                (x2, bend1, bend2) = (x1, x1 + 15, x1 + 15);
            }

            layers.AddRange(Draw.Group($"Wire {i + 1}", Draw.Svg(
                $"""
                <path fill="none" stroke="{card.Accent}" stroke-width="0.7" d="M{Draw.P(x1, y1)} C{Draw.P(bend1, y1)} {Draw.P(bend2, y2)} {Draw.P(x2, y2)}"/>
                <circle cx="{Draw.N(x1)}" cy="{Draw.N(y1)}" r="1" fill="{card.Accent}"/><circle cx="{Draw.N(x2)}" cy="{Draw.N(y2)}" r="1" fill="{card.Accent}"/>
                """)));
        }

        for (var i = 0; i < steps.Length; i++)
        {
            var (x, y) = At(i);
            var illustration = card.Draw();
            looks.AddRange(Looks(illustration, card, i == steps.Length - 1 ? null : steps[i]));
            var scale = side / card.Frame.Side;
            var picture = GroupLayer.Create("Picture", [.. illustration.Layers]) with
            {
                Transform = new Transform(Draw.Mm(x - ((card.Frame.X - (card.Frame.Side / 2)) * scale)), Draw.Mm(y - ((card.Frame.Y - (card.Frame.Side / 2)) * scale)), 0, scale, scale),
            };
            var edge = Draw.Svg($"""<rect id="Frame" x="{Draw.N(x)}" y="{Draw.N(y)}" width="{Draw.N(side)}" height="{Draw.N(side)}" rx="1.2" fill="{Ink}"/>""")[0];
            var kind = steps[i] == "" ? Evaluation.Looks.NodeCatalogue.LayerIn : steps[i].Split(':')[0];
            layers.Add(GroupLayer.Create($"Step {i + 1}", [edge, picture]) with { Clips = true });
            layers.AddRange(Draw.Words(NodeText.Kind(kind), x, y + side + 0.4, side, 7, Ink, weight: 600, name: $"Step {i + 1} name"));
        }

        return Template.Create(title, PhysicalSize.Cards.Poker) with { Layers = [.. layers], Looks = [.. looks] };
    }
}
