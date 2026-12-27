using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation;

/// <summary>One of the three pictures of a card beside its colours (ADR 0062). In each, white is more.</summary>
public enum Finish
{
    /// <summary>Where the card is metal.</summary>
    Foil,

    /// <summary>Where the card is varnished.</summary>
    Gloss,

    /// <summary>How far the card stands up.</summary>
    Height,
}

/// <summary>What a card with finishes is finished with, for whoever shows them: the project's foil and height, and its light.</summary>
public sealed record CardFinishes(ProjectFinishes Stock, GlobalLight Light);

/// <summary>
/// What a drawing step does to the card's finishes: for each, the picture whose brightness times coverage says how much of it the
/// step brings, or null when it brings none. The pictures are worked out as a look's are, from the step drawn
/// without its look at full strength (their <see cref="LayerPicture"/>), and count only where the step itself covers.
/// </summary>
public sealed record StepFinish(Effect? Foil, Effect? Gloss, Effect? Height)
{
    /// <summary>All of the finish, everywhere the step covers.</summary>
    public static Effect Everywhere { get; } = new SolidEffect(RgbColour.White);

    /// <summary>
    /// All of the finish where the layer itself is, for one drawn through a look: its shadow isn't foil, and a torn edge cuts
    /// the foil with the paper.
    /// </summary>
    public static Effect OnLayer { get; } = new FillEffect(LayerPicture.Instance, RgbColour.White, 1);

    /// <summary>
    /// What the Finish row's Raised gives: half the full height, so one raised layer can stand on another, coming up from the
    /// layer's edges over a third of a millimetre with soft shoulders, as pressed card does.
    /// </summary>
    public static Effect Raised { get; } = new OpacityEffect(
        new BlurEffect(new DistanceEffect(LayerPicture.Instance, Length.Millimetre(0.35m), LookSide.Inside), Length.Millimetre(0.2m)), 0.5);

    /// <summary>Whether foil and gloss beneath the step show through it instead of being covered.</summary>
    public bool LetsThrough { get; init; }

    /// <summary>The layer the pictures belong to: what preflight names.</summary>
    public LayerId? Layer { get; init; }

    /// <summary>Whether the step brings any finish, rather than only letting those beneath through.</summary>
    public bool BringsAny => Foil is not null || Gloss is not null || Height is not null;

    public Effect? Of(Finish finish) => finish switch
    {
        Finish.Foil => Foil,
        Finish.Gloss => Gloss,
        Finish.Height => Height,
        _ => throw new ArgumentOutOfRangeException(nameof(finish), finish, null),
    };

    /// <summary>The pictures the step brings.</summary>
    public IEnumerable<Effect> All
    {
        get
        {
            foreach (var effect in new[] { Foil, Gloss, Height })
            {
                if (effect is not null)
                {
                    yield return effect;
                }
            }
        }
    }

    /// <summary>
    /// What <paramref name="layer"/> does to the finishes, from its Finish row and its look; null when it does nothing to them. What
    /// is wired into a finish of the look wins over the row.
    /// </summary>
    public static StepFinish? Of(Layer layer, LookResult look)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(look);
        var whole = look.Effect is null ? Everywhere : OnLayer;
        var finish = new StepFinish(
            Pick(look.Foil, LayerFinish.Foil, whole),
            Pick(look.Gloss, LayerFinish.Gloss, whole),
            Pick(look.Height, LayerFinish.Raised, Raised));
        if (!finish.BringsAny)
        {
            return layer.LetsFinishesThrough ? finish with { LetsThrough = true } : null;
        }

        return finish with { LetsThrough = layer.LetsFinishesThrough, Layer = layer.Id };

        Effect? Pick(Effect? wired, LayerFinish row, Effect given) =>
            wired is not null ? (wired is EmptyPicture ? null : wired) : layer.Finish.HasFlag(row) ? given : null;
    }
}

/// <summary>Whether a project's cards are finished with anything at all, for what only matters when they are.</summary>
public static class FinishUse
{
    /// <summary>Whether any layer of <paramref name="project"/>'s templates, a rule or a look brings foil, gloss or height.</summary>
    public static bool Any(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Templates.Values.Any(Any);
    }

    /// <summary>Whether <paramref name="template"/> has a layer, a rule or a look that brings foil, gloss or height.</summary>
    public static bool Any(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.AllLayers().Any(l => l.Finish != LayerFinish.None || Wired(template.LookOf(l.Id)).Count > 0)
            || template.Rules.Any(r => r.Changes.Any(c => c is SetFinish { Finish: not LayerFinish.None }));
    }

    /// <summary>The finishes something is wired into in <paramref name="look"/>, which decides them instead of the layer's Finish row.</summary>
    public static IReadOnlyList<Finish> Wired(LookGraph? look)
    {
        if (look?.Nodes.FirstOrDefault(n => n.Kind == NodeCatalogue.LookOut) is not { } output)
        {
            return [];
        }

        var wired = look.Links.Where(l => l.To == output.Id).Select(l => l.Input).ToHashSet(StringComparer.Ordinal);
        return [.. Enum.GetValues<Finish>().Where(f => wired.Contains(f.ToString()))];
    }
}
