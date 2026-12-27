using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Draws how much foil, gloss or height a card has at each point (ADR 0062), by walking its steps as the colours are drawn.
/// Foil and gloss are laid like paint: a step brings its own where it covers and covers what is beneath it, unless it lets finishes
/// through. Heights add up, as ink has no thickness and a die presses the whole sheet.
/// </summary>
internal static class FinishPictures
{
    /// <summary>
    /// The steps of <paramref name="list"/> for a drawing of its finishes: cut to the card with its bleed, so their picture is no
    /// larger than that however far a step reaches.
    /// </summary>
    public static IReadOnlyList<DrawOp> Steps(DisplayList list)
    {
        var bleed = list.Bleed;
        var card = new ShapeOp(Transform.At(-bleed, -bleed), 1, new RectangleOutline(list.Size.Width + bleed + bleed, list.Size.Height + bleed + bleed, default), null, null);
        return [new GroupOp(Transform.Identity, 1, list.Ops, card)];
    }

    /// <summary>
    /// The amount of <paramref name="finish"/> that <paramref name="ops"/> leave, in white with that coverage, on a clear canvas. While
    /// drawing, the amount is grey, premultiplied by how much the steps cover: a step's coverage in black hides what is
    /// beneath, and white brings all of the finish.
    /// </summary>
    public static void Draw(SKCanvas canvas, IReadOnlyList<DrawOp> ops, Finish finish, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(sources);
        using var filter = ColourShaders.BrightnessAsWhite();
        using var amount = new SKPaint { ColorFilter = filter };
        Layer(canvas, canvas.LocalClipBounds, amount, sources, on =>
        {
            on.DrawColor(SKColors.Black);
            var bare = true;
            Steps(on, ops, finish, sources, ref bare);
        });
    }

    /// <summary>Whether any of <paramref name="ops"/> has some of <paramref name="finish"/>.</summary>
    public static bool Brings(IEnumerable<DrawOp> ops, Finish finish) => ops.Any(o => Brings(o, finish));

    // While bare, no step before has brought any, so those that only cover have nothing to cover.
    private static void Steps(SKCanvas canvas, IReadOnlyList<DrawOp> ops, Finish finish, IRenderSources sources, ref bool bare)
    {
        var covering = new List<DrawOp>();
        foreach (var op in ops)
        {
            if (op.Opacity <= 0)
            {
                continue;
            }

            if (OnlyCovers(op, finish))
            {
                if (!bare && finish != Finish.Height)
                {
                    covering.Add(op);
                }

                continue;
            }

            Cover(canvas, covering, sources);
            covering.Clear();
            Step(canvas, op, finish, sources, ref bare);
        }

        Cover(canvas, covering, sources);
    }

    // Whether a step brings none of the finish and nothing in it lets any through: all it does is hide what is beneath.
    private static bool OnlyCovers(DrawOp op, Finish finish) =>
        op.Opacity <= 0 || (op.Blend == LayerBlend.Normal && op.Finish?.LetsThrough != true && op.Finish?.Of(finish) is null && op switch
        {
            GroupOp g => g.Children.All(c => OnlyCovers(c, finish)),
            EffectOp { Effect: EmptyPicture } => false,
            EffectOp e => e.Children.All(c => !Brings(c, finish)), // what its look draws covers, whatever is in it
            _ => true,
        });

    private static bool Brings(DrawOp op, Finish finish) => op.Opacity > 0 && (op.Finish?.Of(finish) is not null || op switch
    {
        GroupOp g => g.Children.Any(c => Brings(c, finish)),
        EffectOp e => e.Children.Any(c => Brings(c, finish)),
        _ => false,
    });

    private static void Cover(SKCanvas canvas, List<DrawOp> ops, IRenderSources sources)
    {
        if (ops.Count > 0)
        {
            Coverage(canvas, ops, SKColors.Black, SKBlendMode.SrcOver, sources);
        }
    }

    // What the steps cover, in black or white, laid on with a blend mode.
    private static void Coverage(SKCanvas canvas, IReadOnlyList<DrawOp> ops, SKColor colour, SKBlendMode mode, IRenderSources sources)
    {
        using var filter = SKColorFilter.CreateBlendMode(colour, SKBlendMode.SrcIn);
        using var paint = new SKPaint { ColorFilter = filter, BlendMode = mode };
        Layer(canvas, ops, paint, sources, on => SkiaRenderer.Draw(on, ops, sources));
    }

    // Draws on a layer only as large as the steps, which most of a card's are much smaller than; nothing when they draw nothing.
    private static void Layer(SKCanvas canvas, IReadOnlyList<DrawOp> ops, SKPaint paint, IRenderSources sources, Action<SKCanvas> draw)
    {
        if (EffectPictures.Bounds(ops, sources) is { } box)
        {
            Layer(canvas, SKRect.Create((float)box.X - 1, (float)box.Y - 1, (float)box.Width + 2, (float)box.Height + 2), paint, sources, draw);
        }
    }

    // Skia's own layers are bytes whatever they are drawn on, so where finer steps are wanted the layer is a picture of its own.
    private static void Layer(SKCanvas canvas, SKRect area, SKPaint paint, IRenderSources sources, Action<SKCanvas> draw)
    {
        if (!sources.InHalfFloats)
        {
            var saved = canvas.SaveLayer(area, paint);
            draw(canvas);
            canvas.RestoreToCount(saved);
            return;
        }

        var pixels = SKRectI.Ceiling(canvas.TotalMatrix.MapRect(area), outwards: true);
        if (!pixels.IntersectsWith(canvas.DeviceClipBounds))
        {
            return;
        }

        pixels.Intersect(canvas.DeviceClipBounds);
        using var surface = SKSurface.Create(new SKImageInfo(pixels.Width, pixels.Height, SKColorType.RgbaF16, SKAlphaType.Premul, SKColorSpace.CreateSrgb()))
            ?? throw new InvalidOperationException($"Can't make a {pixels.Width}×{pixels.Height} picture.");
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Translate(-pixels.Left, -pixels.Top);
        surface.Canvas.Concat(canvas.TotalMatrix);
        draw(surface.Canvas);
        using var picture = surface.Snapshot();
        var before = canvas.Save();
        canvas.ResetMatrix();
        canvas.DrawImage(picture, pixels.Left, pixels.Top, paint);
        canvas.RestoreToCount(before);
    }

    private static void Step(SKCanvas canvas, DrawOp op, Finish finish, IRenderSources sources, ref bool bare)
    {
        var mask = op.Finish?.Of(finish);
        var adds = finish == Finish.Height;

        // Ink that blends tints what is beneath rather than hiding it, as ink let through does; and a look that draws nothing
        // is a finish without any ink.
        var noInk = op is EffectOp { Effect: EmptyPicture };
        var through = op.Finish?.LetsThrough == true || op.Blend != LayerBlend.Normal || noInk;
        if (mask is null && (noInk || (through && !Inside(op, finish))))
        {
            return;
        }

        if (mask is null && op is GroupOp { Opacity: >= 1 } open && (adds || !through))
        {
            // Its steps are laid one by one on what is beneath the group, as their colours are.
            var saved = canvas.Save();
            SkiaRenderer.Place(canvas, op.Transform);
            SkiaRenderer.Clip(canvas, open);
            Steps(canvas, open.Children, finish, sources, ref bare);
            canvas.RestoreToCount(saved);
            return;
        }

        bare = false;
        using var tinting = through && !adds ? ColourShaders.AmountAsCoverage() : null;
        using var whole = new SKPaint
        {
            Color = SKColors.White.WithAlpha((byte)Math.Round(255 * op.Opacity)),
            BlendMode = adds ? SKBlendMode.Plus : SKBlendMode.SrcOver,
            ColorFilter = tinting,
        };
        Layer(canvas, noInk ? ((EffectOp)op).Children : [op], whole, sources, on =>
        {
            var solid = op with { Opacity = 1, Blend = LayerBlend.Normal };
            var brings = Inside(op, finish);
            if (mask is null && op is GroupOp)
            {
                Within(on, op, finish, sources);
            }
            else
            {
                // With no ink, the layer the look is of says where its finish goes.
                Coverage(on, noInk ? ((EffectOp)op).Children : [solid], SKColors.Black, SKBlendMode.SrcOver, sources);
                if (brings && !noInk && mask != StepFinish.Everywhere)
                {
                    using var kept = new SKPaint { BlendMode = SKBlendMode.SrcATop };
                    Layer(on, [op], kept, sources, inside => Within(inside, op, finish, sources));
                }
            }

            if (mask is not null && adds && brings)
            {
                // On top of the heights inside it: laid by itself first, where the step covers.
                using var more = new SKPaint { BlendMode = SKBlendMode.Plus };
                Layer(on, [op], more, sources, own =>
                {
                    Coverage(own, [solid], SKColors.Black, SKBlendMode.SrcOver, sources);
                    Bring(own, op, mask, sources);
                });
            }
            else if (mask is not null)
            {
                Bring(on, op, mask, sources);
            }
        });
    }

    // What the steps inside a group or a looked layer bring, on nothing: what covers there covers what is beneath the whole.
    private static void Within(SKCanvas canvas, DrawOp op, Finish finish, IRenderSources sources)
    {
        var saved = canvas.Save();
        SkiaRenderer.Place(canvas, op.Transform);
        if (op is GroupOp { } group)
        {
            SkiaRenderer.Clip(canvas, group);
        }

        var bare = false;
        Steps(canvas, op is GroupOp g ? g.Children : ((EffectOp)op).Children, finish, sources, ref bare);
        canvas.RestoreToCount(saved);
    }

    private static bool Inside(DrawOp op, Finish finish) => op switch
    {
        GroupOp g => g.Children.Any(c => Brings(c, finish)),
        EffectOp e => e.Children.Any(c => Brings(c, finish)),
        _ => false,
    };

    // The step's own amount, over what the canvas holds of the step so far and nowhere else.
    private static void Bring(SKCanvas canvas, DrawOp op, Effect mask, IRenderSources sources)
    {
        if (mask == StepFinish.Everywhere)
        {
            canvas.DrawColor(SKColors.White, SKBlendMode.SrcATop);
            return;
        }

        // The layer as its look finds it, at full strength: how see-through it is counts once, for all the step brings.
        IReadOnlyList<DrawOp> layer = op is EffectOp e
            ? [.. e.Children.Select(Plain)]
            : [Plain(op)];
        if (mask == StepFinish.OnLayer)
        {
            Coverage(canvas, layer, SKColors.White, SKBlendMode.SrcATop, sources);
            return;
        }

        // A mask without an edge, a noise say, goes on as far as the look draws, past the layer's own box.
        if (op is EffectOp { Effect: not EmptyPicture } look && EffectMeasure.IsEndless(mask))
        {
            mask = new BlendEffect(new FillEffect(look.Effect, RgbColour.Black, 1), mask, LookBlend.Normal, 1);
        }

        using var filter = ColourShaders.BrightnessAsWhite();
        using var over = new SKPaint { BlendMode = SKBlendMode.SrcATop, ColorFilter = filter };
        Layer(canvas, [op], over, sources, on => SkiaRenderer.DrawThrough(on, mask, layer, sources));
    }

    private static DrawOp Plain(DrawOp op) => op with { Opacity = 1, Blend = LayerBlend.Normal, Finish = null };
}
