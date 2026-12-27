using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Layouts;

/// <summary>
/// A starting layout made to fit a project: the templates to add, and the fields, swatches and paragraph styles they need
/// that the project doesn't have yet. <see cref="AddTo"/> adds them all, as part of one edit.
/// </summary>
public sealed record FittedLayout(
    Template Front, Template? Back, IReadOnlyList<FieldDef> Fields, IReadOnlyList<Swatch> Swatches, IReadOnlyList<ParagraphStyle> Styles)
{
    /// <summary>The project's field, or the new one, that each of the layout's fields became; one left out isn't there.</summary>
    public required IReadOnlyDictionary<FieldId, FieldId> Partners { get; init; }

    /// <summary>The layout's sample card as a card of the project, to show the layout with; null when it has none.</summary>
    public Card? Sample(StartingLayout layout, SetId set)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Sample is { } card
            ? Card.Create(set) with { Values = card.Values.Where(v => Partners.ContainsKey(v.Key)).GroupBy(v => Partners[v.Key]).ToImmutableDictionary(v => v.Key, v => v.First().Value) }
            : null;
    }

    /// <summary>Adds the template and what it needs. A set given as <paramref name="useIn"/> starts using it if it has no template.</summary>
    public void AddTo(Transaction transaction, SetId? useIn = null)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        foreach (var field in Fields)
        {
            transaction.AddField(field);
        }

        foreach (var swatch in Swatches)
        {
            transaction.AddSwatch(swatch);
        }

        foreach (var style in Styles)
        {
            transaction.AddParagraphStyle(style);
        }

        if (Back is not null)
        {
            transaction.AddTemplate(Back);
        }

        transaction.AddTemplate(Front);
        if (useIn is { } id && transaction.Project.FindSet(id) is { Template: null } set)
        {
            transaction.UpdateSet(set with { Template = Front.Id });
        }
    }
}

/// <summary>
/// Makes a starting layout into a template of a project (ADR 0056), as pure functions. Fields go to their matches, and what
/// has none is left out (<see cref="LayoutFields"/>); a set of another card size gets the layout scaled to fit
/// (<see cref="LayoutSize"/>); swatches are matched by name, the project's own colour winning, and the others are added.
/// </summary>
public static class LayoutFit
{
    /// <summary>Whether cards of <paramref name="cards"/>' size need the layout scaled.</summary>
    public static bool IsScaled(StartingLayout layout, CardSet cards)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(cards);
        return LayoutSize.For(layout.Front.Size, cards.CardSize) != layout.Front.Size;
    }

    /// <param name="project">The project the layout goes into.</param>
    /// <param name="cards">The set it is for, which gives the card size.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="matches">What each of its fields is matched with; a field that isn't there is left out.</param>
    /// <param name="name">The new template's name, which must be free.</param>
    /// <param name="pictures">The names the layout's pictures got in the project, where they differ.</param>
    public static FittedLayout Fit(
        Project project, CardSet cards, StartingLayout layout, IReadOnlyList<FieldMatch> matches, string name, IReadOnlyDictionary<string, string>? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var fields = new List<FieldDef>();
        var partners = new Dictionary<FieldId, FieldId>();
        foreach (var match in matches)
        {
            if (match is { Kind: MatchKind.Existing, To: { } to } && project.Schema.Find(to) is not null)
            {
                partners[match.Field.Id] = to;
            }
            else if (match.Kind == MatchKind.NewField)
            {
                var added = match.Field with { Id = FieldId.New(), Name = Free(match.Field.Name, [.. project.Schema.Fields.Concat(fields).Select(f => f.Name)]) };
                fields.Add(added);
                partners[match.Field.Id] = added.Id;
            }
        }

        var schema = new Schema(project.Schema.Fields.AddRange(fields));
        var size = LayoutSize.For(layout.Front.Size, cards.CardSize);
        Template Made(Template template) => FieldUses.Repair(LayoutSize.Fit(LayoutFields.Replace(template, partners), size), schema);
        var made = (layout.Back is { } b ? new[] { layout.Front, b } : [layout.Front]).Select(Made).ToList();

        // Paragraph styles first, since they bring swatches of their own. The project's style of the same name is used when it
        // looks the same; one that looks different leaves the paragraph with the layout's look, unlinked.
        var swatches = new Swatches(project, schema, layout, made);
        var styles = new List<ParagraphStyle>();
        var styleOf = new Dictionary<ParagraphStyleId, ParagraphStyleId?>();
        foreach (var id in made.SelectMany(t => t.Paragraphs()).Select(p => p.Linked).OfType<ParagraphStyleId>().Distinct().ToList())
        {
            if (layout.Project.FindParagraphStyle(id) is not { } style)
            {
                styleOf[id] = null;
                continue;
            }

            var look = TemplateColours.Map(style.Style, swatches.Map);
            var same = project.ParagraphStyles.Find(s => string.Equals(s.Name.Trim(), style.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (same is null)
            {
                same = new ParagraphStyle(ParagraphStyleId.New(), style.Name, look);
                styles.Add(same);
            }

            styleOf[id] = same.Style == look ? same.Id : null;
        }

        for (var i = 0; i < made.Count; i++)
        {
            var template = made[i]
                .MapColours(swatches.Map)
                .MapParagraphs(p => p.Linked is { } id && styleOf[id] != id ? p with { Linked = styleOf[id] } : p);
            foreach (var image in template.AllLayers().OfType<ImageLayer>().ToList())
            {
                if (pictures?.GetValueOrDefault(image.Asset) is { } asset && asset != image.Asset)
                {
                    template = template.UpdateLayer(image.Id, _ => image with { Asset = asset });
                }
            }

            made[i] = template with
            {
                Looks = [.. template.Looks.Select(l => l with { Graph = l.Graph.MapSettings(v => v is AssetSetting a && pictures?.GetValueOrDefault(a.Asset) is { } asset ? new AssetSetting(asset) : v) })],
            };
        }

        var names = project.Templates.Values.Select(t => t.Name).Append(name.Trim()).ToList();
        var back = layout.Back is null ? null : LayerPanelEdits.CopyOf(made[1], TemplateId.New(), Free(BackName(layout, name.Trim()), names));
        var front = LayerPanelEdits.CopyOf(made[0], TemplateId.New(), name.Trim()) with { Back = back?.Id };
        return new FittedLayout(front, back, fields, swatches.Added, styles) { Partners = partners };
    }

    // The back is named after its front when it was in the layout: "Classic back" for Classic is "Spell back" for Spell.
    private static string BackName(StartingLayout layout, string name) =>
        layout.Back!.Name.StartsWith(layout.Front.Name, StringComparison.CurrentCultureIgnoreCase)
            ? name + layout.Back.Name[layout.Front.Name.Length..]
            : layout.Back.Name;

    private static string Free(string wanted, IReadOnlyCollection<string> taken)
    {
        var name = wanted;
        for (var n = 2; taken.Contains(name, StringComparer.OrdinalIgnoreCase); n++)
        {
            name = $"{wanted} {n}";
        }

        return name;
    }

    /// <summary>Where each of the layout's swatches goes: the project's of the same name, or a new one.</summary>
    private sealed class Swatches
    {
        private readonly Dictionary<SwatchId, Swatch> _to = [];

        public Swatches(Project project, Schema schema, StartingLayout layout, IReadOnlyList<Template> made)
        {
            // The fields that colour something now, whose choices find a swatch by name. The layout's swatches for the choices of
            // its own field aren't worth adding when another took its place; choices without a swatch get one below.
            var colouring = made.SelectMany(t => t.Bindings).Where(b => LayoutUses.IsColour(b.Property)).Select(b => b.Field).Distinct()
                .Select(schema.Find).OfType<FieldDef>().ToList();
            var choices = colouring.SelectMany(f => f.Choices).Select(c => c.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var used = made.SelectMany(t => t.Colours())
                .Concat(made.SelectMany(t => t.Paragraphs()).Select(p => p.Linked).OfType<ParagraphStyleId>().Distinct()
                    .Select(layout.Project.FindParagraphStyle).OfType<ParagraphStyle>().SelectMany(LayoutUses.Colours))
                .OfType<SwatchColour>().Select(c => c.Swatch).ToHashSet();
            var added = new List<Swatch>();
            foreach (var swatch in layout.Project.Swatches)
            {
                if (project.Swatches.Find(s => string.Equals(s.Name.Trim(), swatch.Name.Trim(), StringComparison.OrdinalIgnoreCase)) is { } own)
                {
                    _to[swatch.Id] = own;
                }
                else if (choices.Contains(swatch.Name.Trim()) || used.Contains(swatch.Id))
                {
                    var fresh = swatch with { Id = SwatchId.New() };
                    _to[swatch.Id] = fresh;
                    added.Add(fresh);
                }
            }

            added.AddRange(ChoiceColours.Missing(colouring, [.. project.Swatches, .. added]));
            Added = added;
        }

        public IReadOnlyList<Swatch> Added { get; }

        public Colour Map(Colour colour) => colour is SwatchColour s
            ? _to.TryGetValue(s.Swatch, out var to) ? new SwatchColour(to.Id) : RgbColour.Black
            : colour;
    }
}
