using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation;

/// <summary>
/// What to draw for one card, independent of resolution and output. Coordinates are physical lengths with
/// the origin at the top-left trim corner, x to the right and y down; <see cref="Bleed"/> extends the
/// drawing that far past each trim edge. <see cref="Ops"/> are in drawing order, first at the bottom.
/// Lists compare by content, so an unchanged card gives an equal list.
/// </summary>
public sealed record DisplayList(PhysicalSize Size, Length Bleed, ValueList<DrawOp> Ops)
{
    /// <summary>What the card is finished with (ADR 0062); null for a card with no finishes at all.</summary>
    public CardFinishes? Finishes { get; init; }

    /// <summary>
    /// Every text frame that will be drawn, in drawing order, with where it sits on the card (from its top-left to
    /// card points). Frames in groups are included; invisible ones (opacity 0, or in an invisible group) are not.
    /// </summary>
    public IReadOnlyList<PlacedText> Texts() => [.. Placed<TextOp>().Select(p => new PlacedText(p.Op, p.Placement))];

    /// <summary>
    /// Every project picture that will be drawn, in drawing order, with where it sits on the card, on the same
    /// terms as <see cref="Texts"/>: whoever draws the list finds these pictures ahead of time. The pictures looks use come
    /// after those layers show (ADR 0059), each in the box it is laid over.
    /// </summary>
    public IReadOnlyList<PlacedPicture> Pictures() =>
    [
        .. Placed<ImageOp>().Select(p => new PlacedPicture(p.Op, p.Placement)),
        .. InLooks<AssetEffect>().Select(p =>
        {
            var (box, fit) = LaidIn(p.Effect.Lay, p.Look);
            return new PlacedPicture(new ImageOp(At(box), 1, p.Effect.Asset, Points(box.Width), Points(box.Height), fit), Affine.Translation(box.X, box.Y).Then(p.Placement)) { Look = p.Look.Layer };
        }),
    ];

    /// <summary>
    /// The project pictures that symbols in text will draw (ADR 0030), on the same terms as <see cref="Pictures"/>: each
    /// at its symbol's size before any shrinking to fit, which is the largest it can be drawn, placed at its frame's
    /// top-left. Where it lands depends on the layout, so only its size counts.
    /// </summary>
    public IReadOnlyList<PlacedPicture> SymbolPictures()
    {
        var found = new List<PlacedPicture>();
        foreach (var (text, placement) in Placed<TextOp>())
        {
            foreach (var paragraph in text.Paragraphs)
            {
                foreach (var symbol in paragraph.Content.Runs.Select(r => r.Symbol).OfType<InlineSymbol>())
                {
                    var height = paragraph.Style.Size.Points * symbol.Scale;
                    var width = height * symbol.Aspect;
                    if (symbol.Asset is { } asset)
                    {
                        found.Add(new PlacedPicture(
                            new ImageOp(Transform.Identity, 1, asset, Length.Point((decimal)width), Length.Point((decimal)height), ImageFit.Fill), placement));
                    }
                    else if (symbol.Height.Points > 0)
                    {
                        var scale = Affine.Scale(width / symbol.Width.Points, height / symbol.Height.Points).Then(placement);
                        var inner = new List<(ImageOp, Affine)>();
                        Collect(symbol.Drawing, scale, inner);
                        found.AddRange(inner.Select(p => new PlacedPicture(p.Item1, p.Item2)));
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Every art frame that will be drawn, in drawing order, with where it sits on the card, on the same terms as
    /// <see cref="Texts"/>; then the card's art where looks use it (ADR 0059), in the box it is laid over.
    /// </summary>
    public IReadOnlyList<PlacedArt> Arts() =>
    [
        .. Placed<ArtOp>().Select(p => new PlacedArt(p.Op, p.Placement)),
        .. InLooks<ArtEffect>().Select(p =>
        {
            var (box, fit) = LaidIn(p.Effect.Lay, p.Look);
            return new PlacedArt(
                new ArtOp(At(box), 1, p.Effect.Card, Points(box.Width), Points(box.Height), fit, default, 1, p.Look.Layer), Affine.Translation(box.X, box.Y).Then(p.Placement)) { InLook = true };
        }),
    ];

    /// <summary>Every layer drawn through a look, in drawing order, with where it sits on the card, on the same terms as <see cref="Texts"/>.</summary>
    public IReadOnlyList<(EffectOp Look, Affine Placement)> Looks() => Placed<EffectOp>();

    // Every picture of a kind that looks lay over their layers, for the colours or a finish, each once a look.
    private IEnumerable<(T Effect, EffectOp Look, Affine Placement)> InLooks<T>()
        where T : Effect
    {
        foreach (var (op, placement) in Placed<DrawOp>())
        {
            var effects = op is EffectOp e ? [e.Effect, .. op.Finish?.All ?? []] : op.Finish?.All.ToArray() ?? [];
            if (effects.Length == 0)
            {
                continue;
            }

            // A step with no look of its own is what its finishes are laid over.
            var look = op as EffectOp ?? new EffectOp(Transform.Identity, 1, [op with { Transform = Transform.Identity }], LayerPicture.Instance) { Layer = op.Finish?.Layer };
            foreach (var used in effects.SelectMany(EffectTree.All).OfType<T>().Distinct())
            {
                yield return (used, look, placement);
            }
        }
    }

    // The box a look's picture is drawn at, for its resolution: about the layer's own (exactly where it lies takes laying out
    // its text), or one tile's width, with room for one up to three times as tall, so that is read sharp enough too.
    private static (RectD Box, ImageFit Fit) LaidIn(PictureLay lay, EffectOp look)
    {
        var box = LayerGeometry.Bounds(look.Children);
        return lay.Fit == LookFit.Tile ? (new RectD(box.X, box.Y, lay.Size.Points, lay.Size.Points * 3), ImageFit.Fit) : (box, ImageFit.Fill);
    }

    private static Transform At(RectD box) => Transform.At(Points(box.X), Points(box.Y));

    private static Length Points(double points) => Length.From(points, LengthUnit.Point);

    private List<(T Op, Affine Placement)> Placed<T>()
        where T : DrawOp
    {
        var found = new List<(T, Affine)>();
        Collect(Ops, Affine.Identity, found);
        return found;
    }

    private static void Collect<T>(IEnumerable<DrawOp> ops, Affine parent, List<(T, Affine)> found)
        where T : DrawOp
    {
        foreach (var op in ops.Where(o => o.Opacity > 0))
        {
            var placement = Affine.Of(op.Transform).Then(parent);
            if (op is T wanted)
            {
                found.Add((wanted, placement)); // and what's inside it: a look can hold layers with looks of their own
            }

            switch (op)
            {
                case GroupOp group:
                    Collect(group.Children, placement, found);
                    break;
                case EffectOp effect:
                    Collect(effect.Children, placement, found);
                    break;
            }
        }
    }
}

/// <summary>A text frame on a card and the transform from its own top-left to card points.</summary>
public sealed record PlacedText(TextOp Text, Affine Placement);

/// <summary>A project picture on a card and the transform from its box's top-left to card points.</summary>
public sealed record PlacedPicture(ImageOp Picture, Affine Placement)
{
    /// <summary>The layer whose look uses the picture; null for one a layer or a symbol shows.</summary>
    public LayerId? Look { get; init; }
}

/// <summary>A card's art frame on a card and the transform from its box's top-left to card points.</summary>
public sealed record PlacedArt(ArtOp Art, Affine Placement)
{
    /// <summary>Whether a look uses the art rather than a frame showing it.</summary>
    public bool InLook { get; init; }
}

/// <summary>
/// One drawing step. <see cref="Transform"/> places it in its parent's space: move to (X, Y), then rotate
/// (degrees, clockwise) and scale around that point. <see cref="Opacity"/> applies to the whole step.
/// </summary>
public abstract record DrawOp(Transform Transform, double Opacity)
{
    /// <summary>How the whole step mixes with what is drawn before it.</summary>
    public LayerBlend Blend { get; init; }

    /// <summary>What the step does to the card's foil, gloss and height (ADR 0062); null when it only covers what is beneath it.</summary>
    public StepFinish? Finish { get; init; }

    /// <summary>Whether this step, or any inside it, brings a finish.</summary>
    public bool HasFinish => Opacity > 0 && (Finish is { BringsAny: true } || this switch
    {
        GroupOp g => g.Children.Any(c => c.HasFinish),
        EffectOp e => e.Children.Any(c => c.HasFinish),
        _ => false,
    });

    /// <summary>
    /// Whether the step must be drawn by itself first and then laid on what is there: translucent, so a stroke doesn't
    /// show the fill beneath it, or blended, so its own parts don't blend with each other.
    /// </summary>
    public bool IsLaidOnWhole => Opacity < 1 || Blend != LayerBlend.Normal;

    /// <summary>Whether this step, or any inside it, mixes other than normally.</summary>
    public bool Blends => Opacity > 0 && (Blend != LayerBlend.Normal || this switch
    {
        GroupOp g => g.Children.Any(c => c.Blends),
        EffectOp e => e.Children.Any(c => c.Blends),
        _ => false,
    });
}

/// <summary>
/// Steps drawn together. With <see cref="Clip"/>, everything in the group is cut to that shape's outline;
/// the shape itself is also <see cref="Children"/>' first step, drawn with its own fill and stroke (none
/// makes it a pure mask).
/// </summary>
public sealed record GroupOp(Transform Transform, double Opacity, ValueList<DrawOp> Children, ShapeOp? Clip = null)
    : DrawOp(Transform, Opacity);

/// <summary>
/// A layer drawn through its look (ADR 0044): <see cref="Children"/> are the layer as it draws without one (the
/// <see cref="LayerPicture"/> of <see cref="Effect"/>), and <see cref="Effect"/> says what becomes of that picture, in
/// physical units in this step's space. Whoever draws the list turns the effect into pixels at its own resolution; print
/// keeps the layer itself in vectors where it can (<see cref="EffectParts"/>).
/// </summary>
public sealed record EffectOp(Transform Transform, double Opacity, ValueList<DrawOp> Children, Effect Effect)
    : DrawOp(Transform, Opacity)
{
    /// <summary>The layer whose look this is: what preflight names.</summary>
    public LayerId? Layer { get; init; }
}

/// <summary>A filled and/or stroked outline.</summary>
public sealed record ShapeOp(Transform Transform, double Opacity, Outline Outline, Paint? Fill, Stroke? Stroke)
    : DrawOp(Transform, Opacity);

/// <summary>The shape of a <see cref="ShapeOp"/>, in its own space.</summary>
public abstract record Outline;

/// <summary>A rectangle from (0, 0), with optionally rounded corners.</summary>
public sealed record RectangleOutline(Length Width, Length Height, Length CornerRadius) : Outline;

/// <summary>The ellipse inside the box from (0, 0) to (<see cref="Width"/>, <see cref="Height"/>).</summary>
public sealed record EllipseOutline(Length Width, Length Height) : Outline;

public sealed record PathOutline(PathGeometry Path) : Outline;

/// <summary>A picture from the project's assets, fitted into its box.</summary>
public sealed record ImageOp(Transform Transform, double Opacity, string Asset, Length Width, Length Height, ImageFit Fit)
    : DrawOp(Transform, Opacity)
{
    public PictureScaling Scaling { get; init; }
}

/// <summary>
/// The card's own art, in a frame. Whoever draws the list finds the art for <see cref="Card"/>. <see cref="Layer"/> is
/// the template's art frame it comes from, so the designer can say which frame shows it; it doesn't change the look.
/// </summary>
public sealed record ArtOp(
    Transform Transform, double Opacity, CardId Card, Length Width, Length Height, ImageFit Fit, LengthPoint Offset, double Scale, LayerId? Layer = null)
    : DrawOp(Transform, Opacity)
{
    public PictureScaling Scaling { get; init; }
}

/// <summary>
/// A text frame with its fields filled in, to be laid out in a box. Laying it out into lines and glyphs is the text
/// layer's job (ADR 0003, <c>Hammock.Text</c>), so the list keeps the words and styles: the paragraphs that show on this
/// card (ADR 0029), each in runs of emphasis (ADR 0028) over its paragraph's style, and how they fit the frame.
/// <see cref="Layer"/> is the template's text frame it comes from, so the designer can say which frame is overset; it
/// doesn't change the look.
/// </summary>
public sealed record TextOp(
    Transform Transform, double Opacity, ValueList<ParagraphOp> Paragraphs, TextFit Fit, Length Width, Length Height, LayerId? Layer = null)
    : DrawOp(Transform, Opacity)
{
    /// <summary>The line around the letters, behind them, or null for none.</summary>
    public Stroke? Stroke { get; init; }

    /// <summary>The words alone, paragraphs on lines of their own, without their emphasis.</summary>
    public string Text => string.Join("\n", Paragraphs.Select(p => p.Content.Plain));

    /// <summary>A frame of one paragraph in one style, fitted the default way.</summary>
    public static TextOp Of(Transform transform, RichText content, TextStyle style, Length width, Length height, TextFit? fit = null) =>
        new(transform, 1, [new ParagraphOp(content, style)], fit ?? TextFit.Default, width, height);
}

/// <summary>One paragraph of a text frame: its words, filled in for the card, and its look.</summary>
public sealed record ParagraphOp(RichText Content, TextStyle Style)
{
    /// <summary>
    /// Whether it carries on the paragraph before, as the next line of the same field's value (decision S, ADR 0035): it
    /// is parted from it by the style's space between paragraphs, takes no divider, and belongs to the same frame
    /// paragraph when one is clicked.
    /// </summary>
    public bool Continues { get; init; }

    /// <summary>Whether it is a bullet: its style's bullet hangs before it, and its lines start in by the bullet's indent.</summary>
    public bool Bulleted { get; init; }
}

/// <summary>
/// A text frame once laid out: its glyphs and dividers as outlines, in points from the frame's top-left, each piece to be
/// filled with its colour. Outlines draw the same on screen, in pictures and in print, and need no fonts afterwards.
/// </summary>
/// <param name="Pieces">The outlines that fit in the frame, a piece per paragraph and divider.</param>
/// <param name="FittedScale">How much the text shrank to fit: 1 when it didn't, 0.8 when every size became 80 %.</param>
/// <param name="Overset">Text that didn't fit, even at the smallest size allowed; it isn't drawn.</param>
/// <param name="FontMissing">A style's font couldn't be found, so a stand-in was used. Never silent: report it.</param>
public sealed record LaidOutText(ValueList<InkedOutline> Pieces, double FittedScale, bool Overset, bool FontMissing)
{
    /// <summary>The symbols in the lines that fit (ADR 0030), drawn over the outlines.</summary>
    public ValueList<PlacedSymbol> Symbols { get; init; }

    /// <summary>Whether a <c>{Name}</c> that no symbol has is shown, flagged.</summary>
    public bool HasUnknownSymbols { get; init; }

    /// <summary>
    /// Where each paragraph that got a line starts, from the frame's top, in the frame's paragraph order: what a click in
    /// the frame finds its paragraph by. Paragraphs pushed out by overset text have none.
    /// </summary>
    public ValueList<Length> ParagraphTops { get; init; }

    /// <summary>The paragraph a point <paramref name="y"/> below the frame's top falls in: the last that starts above it.</summary>
    public int ParagraphAt(Length y)
    {
        var index = 0;
        for (var i = 1; i < ParagraphTops.Count; i++)
        {
            if (ParagraphTops[i] <= y)
            {
                index = i;
            }
        }

        return index;
    }

    /// <summary>Every outline, whatever its colour.</summary>
    public PathGeometry Glyphs => new([.. Pieces.SelectMany(p => p.Outline.Figures)]);

    /// <summary>
    /// The line around the letters, to draw before them: twice as wide as asked, so all of <paramref name="stroke"/>'s
    /// width shows beyond their edge (ADR 0051). The rules between paragraphs have none. Null when there is nothing to draw.
    /// </summary>
    public ShapeOp? Outlined(Stroke? stroke)
    {
        var letters = stroke is null ? [] : (ValueList<PathFigure>)[.. Pieces.Where(p => !p.IsRule).SelectMany(p => p.Outline.Figures)];
        return letters.IsEmpty
            ? null
            : new ShapeOp(Transform.Identity, 1, new PathOutline(new PathGeometry(letters)), null, stroke! with { Width = stroke.Width + stroke.Width, Dashes = default });
    }
}

/// <summary>Outlines to fill with one colour.</summary>
public sealed record InkedOutline(PathGeometry Outline, Colour Colour)
{
    /// <summary>Whether this is the rule above a paragraph rather than letters.</summary>
    public bool IsRule { get; init; }
}

/// <summary>
/// A symbol in laid-out text: its box in points from the frame's top-left (<see cref="X"/>, <see cref="Y"/> its top-left
/// corner), and the colour of the text around it, which a tinted symbol takes.
/// </summary>
public sealed record PlacedSymbol(InlineSymbol Symbol, Length X, Length Y, Length Width, Length Height, Colour Ink);
