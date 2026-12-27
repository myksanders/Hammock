using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>
/// The pictures of a card's foil, gloss and height, and how they show over its colours (ADR 0062). The rules are checked on a 40 pt
/// card with squares on it, the looks as golden pictures.
/// </summary>
public sealed class FinishDrawingTests : IDisposable
{
    private readonly ReferenceCards.Sources _sources = new();

    public void Dispose() => _sources.Dispose();

    private sealed class Showing(IRenderSources sources, FinishView view) : IRenderSources
    {
        public LaidOutText? Text(TextOp text) => sources.Text(text);

        public SourceImage? Asset(string asset) => sources.Asset(asset);

        public SourceImage? Art(CardId card) => sources.Art(card);

        public FinishView Finishes => view;
    }

    private static Length Pt(decimal points) => Length.Point(points);

    private static readonly RgbColour Red = new(0xC0, 0x30, 0x20);

    // Three steps of a card: beneath, the one asked about, and nothing else. Big covers the card, the others its middle.
    private static ShapeOp Big(RgbColour? colour = null, StepFinish? finish = null) =>
        new(Transform.Identity, 1, new RectangleOutline(Pt(40), Pt(40), Length.Zero), new SolidPaint(colour ?? RgbColour.White), null) { Finish = finish };

    private static ShapeOp Middle(double opacity = 1, RgbColour? colour = null, StepFinish? finish = null, LayerBlend blend = LayerBlend.Normal) =>
        new(Transform.At(Pt(10), Pt(10)), opacity, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(colour ?? Red), null) { Finish = finish, Blend = blend };

    private static readonly StepFinish Foil = new(StepFinish.Everywhere, null, null);
    private static readonly StepFinish Through = new(null, null, null) { LetsThrough = true };

    private static StepFinish High(double height) => new(null, null, new SolidEffect(Grey(height)));

    private static RgbColour Grey(double brightness) => new((byte)Math.Round(255 * brightness), (byte)Math.Round(255 * brightness), (byte)Math.Round(255 * brightness));

    private static DisplayList Card(params DrawOp[] ops) =>
        new(new PhysicalSize(Pt(40), Pt(40)), Length.Zero, [.. ops]) { Finishes = new CardFinishes(ProjectFinishes.Default, GlobalLight.Default) };

    private SKBitmap Draw(DisplayList list, FinishView view)
    {
        using var image = SkiaRenderer.Render(list, 144, withBleed: false, new Showing(_sources, view));
        return SKBitmap.FromImage(image);
    }

    // How much of a finish there is in the middle of the card and at its corner, from 0 to 1.
    private (double Middle, double Corner) Amount(FinishView view, params DrawOp[] ops)
    {
        using var picture = Draw(Card(ops), view);
        return (picture.GetPixel(40, 40).Green / 255.0, picture.GetPixel(6, 6).Green / 255.0);
    }

    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - 0.02, expected + 0.02);

    [Fact]
    public void Layers_above_cover_foil_unless_they_let_it_through()
    {
        var (middle, corner) = Amount(FinishView.Foil, Big(finish: Foil), Middle());
        Near(0, middle);
        Near(1, corner);

        Near(1, Amount(FinishView.Foil, Big(finish: Foil), Middle(finish: Through)).Middle);
    }

    [Fact]
    public void A_see_through_layer_covers_foil_as_far_as_it_shows() =>
        Near(0.7, Amount(FinishView.Foil, Big(finish: Foil), Middle(0.3)).Middle);

    [Fact]
    public void A_see_through_foil_layer_brings_as_much_foil_as_it_shows() =>
        Near(0.4, Amount(FinishView.Foil, Big(), Middle(0.4, finish: Foil)).Middle);

    [Fact]
    public void Ink_that_blends_tints_the_foil_beneath_it() =>
        Near(1, Amount(FinishView.Foil, Big(finish: Foil), Middle(blend: LayerBlend.Multiply)).Middle);

    [Fact]
    public void Heights_add_up_and_ink_over_them_doesnt_flatten_them()
    {
        Near(0.75, Amount(FinishView.Height, Big(finish: High(0.5)), Middle(finish: High(0.25))).Middle);
        Near(1, Amount(FinishView.Height, Big(finish: High(0.7)), Middle(finish: High(0.7))).Middle); // no higher than full
        Near(0.5, Amount(FinishView.Height, Big(finish: High(0.5)), Middle()).Middle);
    }

    [Fact]
    public void Foil_inside_a_group_is_covered_and_faded_with_the_group()
    {
        DrawOp Group(double opacity) => new GroupOp(Transform.At(Pt(10), Pt(10)), opacity, [new ShapeOp(Transform.Identity, 1, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(Red), null) { Finish = Foil }], null);

        Near(1, Amount(FinishView.Foil, Big(), Group(1)).Middle);
        Near(0.5, Amount(FinishView.Foil, Big(), Group(0.5)).Middle);
        Near(0, Amount(FinishView.Foil, Big(), Group(1), Middle()).Middle);
    }

    [Fact]
    public void A_look_that_draws_no_ink_still_brings_its_foil()
    {
        var brings = new EffectOp(Transform.Identity, 1, [Middle()], new EmptyPicture()) { Finish = new StepFinish(StepFinish.OnLayer, null, null) };

        var (middle, corner) = Amount(FinishView.Foil, Big(), brings);
        Near(1, middle);
        Near(0, corner);
        using var ink = Draw(Card(Big(), brings), FinishView.InkOnly);
        Assert.Equal(SKColors.White, ink.GetPixel(40, 40));
    }

    [Fact]
    public void Only_the_finish_asked_for_shows_and_a_card_without_any_is_black()
    {
        Near(0, Amount(FinishView.Gloss, Big(finish: Foil)).Middle);
        using var plain = Draw(Card(Big()) with { Finishes = null }, FinishView.Foil);
        Assert.Equal(SKColors.Black, plain.GetPixel(40, 40));
    }

    [Fact]
    public void Without_finishes_a_card_draws_exactly_as_before()
    {
        var list = CardEvaluator.Evaluate(ReferenceCards.Blending(), ReferenceCards.Card("Unit", 1));
        using var before = SkiaRenderer.Render(list, 72, withBleed: true, _sources);
        using var now = SkiaRenderer.Render(list, 72, withBleed: true, new Showing(_sources, FinishView.All));

        using var pixels = new Pair(SKBitmap.FromImage(before), SKBitmap.FromImage(now));
        Assert.True(pixels.A.Bytes.AsSpan().SequenceEqual(pixels.B.Bytes));
    }

    // Exports and print draw the ink alone, so a card with finishes prints as it did without them.
    [Fact]
    public void A_finished_card_without_a_foil_plate_is_its_ink_alone()
    {
        var finished = CardEvaluator.Evaluate(ReferenceCards.Finishes(), ReferenceCards.Card("Unit", 1));
        var plain = CardEvaluator.Evaluate(ReferenceCards.Finishes(finished: false), ReferenceCards.Card("Unit", 1));
        Assert.NotNull(finished.Finishes);
        Assert.Null(plain.Finishes);
        using var a = SkiaRenderer.Render(finished, 72, withBleed: true, _sources);
        using var b = SkiaRenderer.Render(plain, 72, withBleed: true, _sources);

        using var pixels = new Pair(SKBitmap.FromImage(a), SKBitmap.FromImage(b));
        Assert.True(pixels.A.Bytes.AsSpan().SequenceEqual(pixels.B.Bytes));
    }

    private readonly record struct Pair(SKBitmap A, SKBitmap B) : IDisposable
    {
        public void Dispose()
        {
            A.Dispose();
            B.Dispose();
        }
    }

    public static TheoryData<FoilKind, FoilPattern> Stocks => new()
    {
        { FoilKind.Silver, FoilPattern.Plain }, { FoilKind.Gold, FoilPattern.Plain }, { FoilKind.Coloured, FoilPattern.Plain }, { FoilKind.Holographic, FoilPattern.Plain },
        { FoilKind.Holographic, FoilPattern.Sparkle }, { FoilKind.Holographic, FoilPattern.Rays }, { FoilKind.Holographic, FoilPattern.Cracked },
    };

    [Theory]
    [MemberData(nameof(Stocks))]
    public void Each_foil_shows_as_approved(FoilKind foil, FoilPattern pattern)
    {
        var list = CardEvaluator.Evaluate(ReferenceCards.Finishes(), ReferenceCards.Card("Unit", 1));
        list = list with { Finishes = list.Finishes! with { Stock = ProjectFinishes.Default with { Foil = foil, Pattern = pattern } } };
        Check(foil == FoilKind.Holographic ? $"finish-holographic-{pattern}" : $"finish-{foil}", list, FinishView.All);
    }

    public static TheoryData<string> FinishEffects => [BuiltInRecipes.FoilEdge, BuiltInRecipes.FoilSparkle, BuiltInRecipes.Raised];

    [Theory]
    [MemberData(nameof(FinishEffects))]
    public void Each_built_in_effect_with_a_finish_shows_as_approved(string key) =>
        Check($"finish-effect-{key}", CardEvaluator.Evaluate(ReferenceCards.OneEffect(key), ReferenceCards.Card("Unit", 1)), FinishView.All);

    [Theory]
    [InlineData(FinishView.Foil)]
    [InlineData(FinishView.Gloss)]
    [InlineData(FinishView.Height)]
    public void Each_finish_alone_shows_as_approved(FinishView view) =>
        Check($"finish-only-{view}", CardEvaluator.Evaluate(ReferenceCards.Finishes(), ReferenceCards.Card("Unit", 1)), view);

    private void Check(string name, DisplayList list, FinishView view)
    {
        using var image = SkiaRenderer.Render(list, 150, withBleed: false, new Showing(_sources, view));
        GoldenImage.Check(name.ToLowerInvariant(), image);
    }
}
