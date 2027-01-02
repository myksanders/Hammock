using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Layouts;

namespace Hammock.Services.Editing;

/// <summary>What happens to the design on a card that gets another size.</summary>
public enum ResizeDesign
{
    /// <summary>Everything is scaled evenly to fit.</summary>
    Scale,

    /// <summary>Everything stays the size it is, in the middle.</summary>
    Keep,
}

/// <summary>
/// Gives a set's cards, or only those of one template, another size (ADR 0065): worked out first, so a window can say what it
/// will do, then made with <see cref="Apply"/>. Either way the design goes in the middle, and what ran to an edge of the card
/// still does.
/// </summary>
/// <remarks>
/// A template may have a size of its own, for a few cards that stand out. Changing the set's size leaves those alone. Cards
/// outside the change never change: a template or back they share is copied.
/// </remarks>
public sealed record CardResize
{
    private readonly Project _project;
    private readonly PhysicalSize _from;
    private readonly ValueList<TemplateId> _all;

    private CardResize(Project project, SetId set, TemplateId? only, PhysicalSize size, ResizeDesign design)
    {
        _project = project;
        (Set, Only, Size, Design) = (set, only, size, design);
        var cards = project.FindSet(set) ?? throw new KeyNotFoundException($"Set {set} doesn't exist.");
        if (only is { } one)
        {
            _from = project.Templates[one].Size;
            Fronts = [one];
            OwnSize = [];
            Copied = [];
        }
        else
        {
            _from = cards.CardSize;
            var used = cards.Templates.Distinct().ToList();
            var same = used.Where(t => IsSize(project.Templates[t].Size, cards.CardSize)).ToList();

            // None has the set's size, when that was once changed without them: then it is theirs that changes.
            Fronts = [.. same.Count > 0 ? same : used];
            OwnSize = [.. used.Except(Fronts)];
            Copied = [.. Fronts.Where(t => project.Sets.Any(s => s.Id != set && s.Templates.Contains(t)))];
        }

        var backs = Fronts.Select(f => project.Templates[f].Back).OfType<TemplateId>().Distinct();
        _all = [.. Fronts.Concat(backs)];
        Unlinked = [.. Scales().Count == 0 ? [] : LinkedStyles(_all).Except(MovingStyles())];
    }

    /// <param name="project">The project as it is now.</param>
    /// <param name="set">The set whose cards change.</param>
    /// <param name="only">The one template whose cards change, or null for the whole set.</param>
    /// <param name="size">The new size, the way up of the set, or of <paramref name="only"/>: others that lie the other way stay so.</param>
    /// <param name="design">What happens to what is on the cards.</param>
    public static CardResize Of(Project project, SetId set, TemplateId? only, PhysicalSize size, ResizeDesign design)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new CardResize(project, set, only, size, design);
    }

    public SetId Set { get; }

    public TemplateId? Only { get; }

    public PhysicalSize Size { get; }

    public ResizeDesign Design { get; }

    /// <summary>The fronts that change.</summary>
    public ValueList<TemplateId> Fronts { get; }

    /// <summary>The set's fronts with a size of their own, which keep it.</summary>
    public ValueList<TemplateId> OwnSize { get; }

    /// <summary>The fronts another set draws cards with too, so this set gets copies of them.</summary>
    public ValueList<TemplateId> Copied { get; }

    /// <summary>
    /// The paragraph styles that other templates keep using at their old size, so the changed text keeps its look but is no
    /// longer linked to them.
    /// </summary>
    public ValueList<ParagraphStyleId> Unlinked { get; }

    /// <summary>Whether anything would change.</summary>
    public bool IsChange =>
        (Only is null && _project.FindSet(Set)!.CardSize != Size) || _all.Any(t => _project.Templates[t].Size != SizeFor(_project.Templates[t]));

    /// <summary>Makes the change. Returns each front that was copied, with its copy.</summary>
    internal IReadOnlyDictionary<TemplateId, TemplateId> Apply(Transaction t)
    {
        var scales = Scales();

        // Copies first: a back that only changing fronts share changes with them, and any other is copied too.
        var copies = new Dictionary<TemplateId, TemplateId>();
        TemplateId Copy(TemplateId of)
        {
            var copy = copies[of] = TemplateId.New();
            TemplateCommands.AddCopy(t, of, copy, TemplateCommands.FreeName(t.Project, t.GetTemplate(of).Name));
            return copy;
        }

        var fronts = Fronts.ToDictionary(f => f, f => Copied.Contains(f) ? Copy(f) : f);
        var backs = new Dictionary<TemplateId, TemplateId>();
        foreach (var back in _all.Skip(Fronts.Count))
        {
            var shared = t.Project.Templates.Values.Any(x => x.Back == back && !fronts.ContainsValue(x.Id));
            backs[back] = shared ? Copy(back) : back;
        }

        // A front and its back have to be one size at all times, so they part while they change.
        foreach (var front in fronts.Values)
        {
            t.UpdateTemplate(front, x => x with { Back = null });
        }

        var changed = new Dictionary<TemplateId, (Template Before, Template After)>();
        foreach (var (from, to) in fronts.Concat(backs))
        {
            var before = t.GetTemplate(to);
            var after = Resized(before, scales)
                .MapParagraphs(p => p.Linked is { } id && Unlinked.Contains(id) ? p with { Linked = null } : p);
            changed[from] = (before, after);
        }

        // Only now, as a style takes the text linked to it along, which is scaled already.
        foreach (var style in MovingStyles())
        {
            var old = _project.FindParagraphStyle(style)!;
            t.UpdateParagraphStyle(old with { Style = LayoutSize.Scale(old.Style, scales.Values.First()) });
        }

        foreach (var (_, after) in changed.Values)
        {
            t.UpdateTemplate(after);
        }

        foreach (var (from, to) in fronts)
        {
            if (_project.Templates[from].Back is { } back)
            {
                t.UpdateTemplate(to, x => x with { Back = backs[back] });
            }
        }

        MoveArt(t, changed);
        if (Only is null)
        {
            t.UpdateSet(t.Project.FindSet(Set)! with
            {
                CardSize = Size,
                Template = _project.FindSet(Set)!.Template is { } own ? fronts.GetValueOrDefault(own, own) : null,
                TemplateRules = [.. _project.FindSet(Set)!.TemplateRules.Select(r => r with { Template = fronts.GetValueOrDefault(r.Template, r.Template) })],
            });
        }

        return fronts.Where(f => f.Key != f.Value).ToDictionary();
    }

    // --- Sizes ---

    private static bool IsSize(PhysicalSize size, PhysicalSize other) => size == other || size == other.Rotated;

    // A template that lies the other way than the rest still does.
    private PhysicalSize SizeFor(Template template) => template.Size.IsPortrait == _from.IsPortrait ? Size : Size.Rotated;

    // One scale for all templates of a size, so text that was the same size on two kinds of card still is. None when nothing is scaled.
    private Dictionary<PhysicalSize, double> Scales() => Design == ResizeDesign.Keep
        ? []
        : _all.Select(id => _project.Templates[id])
            .GroupBy(x => Upright(x.Size))
            .Select(g => (Size: g.Key, Scale: g.Min(x => LayoutSize.ScaleToFit(x, SizeFor(x)))))
            .Where(g => Math.Abs(g.Scale - 1) > 1e-6)
            .ToDictionary(g => g.Size, g => g.Scale);

    private Template Resized(Template template, Dictionary<PhysicalSize, double> scales)
    {
        var size = SizeFor(template);
        if (size == template.Size)
        {
            return template;
        }

        // The bleed the size usually has follows the size; one chosen by hand stays.
        var bleed = template.Bleed == Template.BleedFor(template.Size) ? Template.BleedFor(size) : Length.Max(template.Bleed, Template.BleedFor(size));
        var result = LayoutSize.Fit(template, size, scales.GetValueOrDefault(Upright(template.Size), 1), bleed);
        foreach (var was in template.AllLayers().OfType<ArtFrameLayer>().Where(a => a.Fit == ImageFit.Manual))
        {
            result = result.UpdateLayer(was.Id, l =>
            {
                var now = (ArtFrameLayer)l;
                var (offset, scale) = InFrame(was, now, was.Offset, was.Scale);
                return now with { Offset = offset, Scale = scale };
            });
        }

        return result;
    }

    // --- Paragraph styles ---

    private IEnumerable<ParagraphStyleId> LinkedStyles(IEnumerable<TemplateId> templates) =>
        templates.SelectMany(t => _project.Templates[t].Paragraphs()).Select(p => p.Linked).OfType<ParagraphStyleId>()
            .Where(s => _project.FindParagraphStyle(s) is not null).Distinct();

    // The styles to scale themselves: only changing templates use them, all at one scale. What is copied stays in use as it is.
    private List<ParagraphStyleId> MovingStyles()
    {
        var scales = Scales();
        if (scales.Count == 0 || _all.Any(t => !scales.ContainsKey(Upright(_project.Templates[t].Size))) || scales.Values.Distinct().Count() > 1)
        {
            return [];
        }

        var staying = _project.Templates.Keys.Where(t => !_all.Contains(t) || Copied.Contains(t)
            || _project.Templates.Values.Any(x => x.Back == t && (!Fronts.Contains(x.Id) || Copied.Contains(x.Id))));
        return [.. LinkedStyles(_all).Except(LinkedStyles(staying))];
    }

    private static PhysicalSize Upright(PhysicalSize size) => size.IsPortrait ? size : size.Rotated;

    // --- Art placed by hand ---

    // Art placed on a card by hand moves with its frame.
    private void MoveArt(Transaction t, Dictionary<TemplateId, (Template Before, Template After)> changed)
    {
        foreach (var card in _project.Cards.Values.Where(c => c.Art?.Crop is not null && (Only is not null || c.Set == Set)))
        {
            if (_project.FindSet(card.Set)?.TemplateFor(card) is { } front && Fronts.Contains(front) && changed.TryGetValue(front, out var template)
                && template.Before.AllLayers().OfType<ArtFrameLayer>().FirstOrDefault() is { } was && template.After.FindLayer(was.Id) is ArtFrameLayer now)
            {
                var (offset, scale) = InFrame(was, now, card.Art!.Crop!.Offset, card.Art.Crop.Scale);
                t.UpdateCard(card.WithArt(card.Art with { Crop = new ArtCrop(offset, scale) }));
            }
        }
    }

    // What was in the middle of the frame stays there, and art that covered the frame still does.
    private static (LengthPoint Offset, double Scale) InFrame(ArtFrameLayer was, ArtFrameLayer now, LengthPoint offset, double scale)
    {
        var by = Math.Max(now.Width.Points / was.Width.Points, now.Height.Points / was.Height.Points);
        static Length Along(Length was, Length now, Length offset, double by) =>
            Length.From((now.Points / 2) - (((was.Points / 2) - offset.Points) * by), LengthUnit.Point);
        return (new LengthPoint(Along(was.Width, now.Width, offset.X, by), Along(was.Height, now.Height, offset.Y, by)), scale * by);
    }
}
