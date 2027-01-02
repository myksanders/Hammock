using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>Looks on a canvas that mustn't wait (ADR 0050): a stand-in at once, the look itself from the background.</summary>
public sealed class LiveLooksTests
{
    private static readonly TimeSpan Never = TimeSpan.FromTicks(1);
    private static readonly TimeSpan Always = TimeSpan.FromHours(1);

    private static Length Mm(decimal mm) => Length.Millimetre(mm);

    private static readonly ShapeOp Panel = new(Transform.At(Mm(6), Mm(8)), 1, new RectangleOutline(Mm(40), Mm(22), Mm(2)), new SolidPaint(new RgbColour(0x4F, 0x7C, 0xC4)), null);

    // A bevel in small: distance, blur, height and light.
    private static BlendEffect Bevel(double angle, decimal soft = 0.4m) => new BlendEffect(LayerPicture.Instance,
        new LightEffect(new HeightNormalEffect(new BlurEffect(new DistanceEffect(LayerPicture.Instance, Mm(1.5m), LookSide.Inside), Mm(soft)), Mm(1.5m)), RgbColour.White, angle, 30, LightPart.Highlights),
        LookBlend.Screen, 1);

    // Lets the clock run until everything wanted is drawn. It stands still before, however slow the computer.
    private static async Task SettleAsync(LiveLooks live, FakeTimeProvider clock)
    {
        var idle = live.IdleAsync();
        while (!idle.IsCompleted)
        {
            clock.Advance(TimeSpan.FromMilliseconds(200));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        await idle;
    }

    private static SKImage Paint(Effect effect, IRenderSources sources, double zoom, double pan = 0)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 300, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Translate((float)(pan + 0.37), (float)(pan + 0.61));
        surface.Canvas.Scale((float)zoom);
        SkiaRenderer.DrawThrough(surface.Canvas, effect, [Panel], sources);
        return surface.Snapshot();
    }

    private static SKImage Paint(LiveLooks live, LookPictures kept, Effect effect, double zoom, object? canvas = null, double pan = 0)
    {
        using var pass = live.Begin(canvas ?? live);
        return Paint(effect, new Sources(kept, pass), zoom, pan);
    }

    private static double Average(SKImage a, SKImage b)
    {
        using var x = SKBitmap.FromImage(a);
        using var y = SKBitmap.FromImage(b);
        var total = 0L;
        for (var i = 0; i < x.ByteCount; i++)
        {
            total += Math.Abs(x.GetPixelSpan()[i] - y.GetPixelSpan()[i]);
        }

        return (double)total / x.ByteCount;
    }

    [Fact]
    public async Task A_slow_look_shows_a_stand_in_at_once_and_then_exactly_the_look_an_export_would_draw()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.Zero);
        var refined = 0;
        live.Refined += (_, _) => refined++;
        using var full = Paint(Bevel(120), new Sources(null, null), 2.5);

        using var first = Paint(live, kept, Bevel(120), 2.5);
        await live.IdleAsync();
        using var second = Paint(live, kept, Bevel(120), 2.5);

        Assert.InRange(Average(full, first), 0.01, 12); // coarse, but the same look in the same place
        Assert.Equal(0, Average(full, second));
        Assert.Equal(1, refined);
    }

    /// <summary>Drawing a card's finishes walks every step of the card in one node. That says nothing about how quick a shadow is.</summary>
    [Fact]
    public void Drawing_a_cards_foil_doesnt_make_other_looks_seem_slow()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Always, TimeSpan.Zero);
        var foil = new FinishPicture(Finish.Foil);
        var (pace, finishes) = (live.Pace(Bevel(120)), live.Pace(foil));

        Paint(live, kept, foil, 2.5).Dispose();

        Assert.Equal(pace, live.Pace(Bevel(120)));
        Assert.NotEqual(finishes, live.Pace(foil));

        Paint(live, kept, Bevel(120), 2.5).Dispose();
        Assert.NotEqual(pace, live.Pace(Bevel(120)));
    }

    [Fact]
    public async Task Changing_one_layers_look_leaves_an_alike_layers_look_as_it_was()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.Zero);
        using var full = Paint(Bevel(120), new Sources(null, null), 2.5);
        using (Paint(live, kept, Bevel(120), 2.5))
        {
        }

        await live.IdleAsync();
        foreach (var soft in new[] { 0.2m, 0.8m, 1.2m })
        {
            using var changed = Paint(live, kept, Bevel(120, soft), 2.5);
            await live.IdleAsync();
            using var other = Paint(live, kept, Bevel(120), 2.5);
            Assert.Equal(0, Average(full, other));
        }
    }

    [Fact]
    public void A_look_quick_enough_for_one_frame_is_drawn_in_full_straight_away()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Always, TimeSpan.Zero);
        using var full = Paint(Bevel(120), new Sources(null, null), 2.5);
        using var first = Paint(live, kept, Bevel(120), 2.5);
        Assert.Equal(0, Average(full, first));
    }

    [Fact]
    public async Task Zooming_shows_the_picture_already_drawn_until_the_new_size_is_ready()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.Zero);
        using (Paint(live, kept, Bevel(120), 2.5))
        {
        }

        await live.IdleAsync();
        await live.StopAsync();
        var drawn = kept.Drawn;
        using var zoomed = Paint(live, kept, Bevel(120), 3);
        using var full = Paint(Bevel(120), new Sources(null, null), 3);

        Assert.Equal(drawn, kept.Drawn); // stretched, not drawn
        Assert.InRange(Average(full, zoomed), 0.01, 3);
    }

    [Fact]
    public async Task Only_the_last_of_a_quick_run_of_changes_is_drawn_in_full()
    {
        var clock = new FakeTimeProvider();
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.FromMilliseconds(200), clock);
        var refined = 0;
        live.Refined += (_, _) => refined++;
        for (var angle = 0; angle <= 20; angle++)
        {
            using var _ = Paint(live, kept, Bevel(angle), 1);
        }

        await SettleAsync(live, clock);
        Assert.Equal(1, refined);
        Assert.NotNull(live.TimesOf(Bevel(20)));
        Assert.Null(live.TimesOf(Bevel(10)));
    }

    [Fact]
    public async Task Each_canvas_gets_its_own_look_and_one_that_goes_away_asks_for_nothing_more()
    {
        var clock = new FakeTimeProvider();
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.FromMilliseconds(100), clock);
        var (one, two, gone) = (new object(), new object(), new object());
        using (Paint(live, kept, Bevel(10), 1, one))
        using (Paint(live, kept, Bevel(20), 1, two))
        using (Paint(live, kept, Bevel(30), 1, gone))
        {
        }

        live.Forget(gone);
        await SettleAsync(live, clock);
        Assert.NotNull(live.TimesOf(Bevel(10)));
        Assert.NotNull(live.TimesOf(Bevel(20)));
        Assert.Null(live.TimesOf(Bevel(30)));
    }

    [Fact]
    public async Task The_times_name_every_picture_of_the_look()
    {
        using var kept = new LookPictures();
        using var live = new LiveLooks(kept, Never, TimeSpan.Zero);
        using (Paint(live, kept, Bevel(120), 2))
        {
        }

        await live.IdleAsync();
        var times = live.TimesOf(Bevel(120))!;
        Assert.True(EffectTree.All(Bevel(120)).SetEquals(times.Keys));
        Assert.All(times.Values, t => Assert.True(t > TimeSpan.Zero));
    }

    [Fact]
    public void Pictures_between_nodes_kept_from_the_last_drawing_give_the_same_look_as_drawing_it_all()
    {
        var area = EffectPictures.Area(Bevel(0), [Panel], NoSources.Instance)!.Value;
        using var raster = new EffectRaster([Panel], area, 2, NoSources.Instance);
        using (raster.Render(Bevel(0), NoSources.Instance, TestContext.Current.CancellationToken))
        {
        }

        var normals = raster.Image(((LightEffect)Bevel(0).Above).Normals);
        using var again = raster.Render(Bevel(90), NoSources.Instance, TestContext.Current.CancellationToken);
        using var afresh = EffectRaster.Render(Bevel(90), [Panel], area, 2, NoSources.Instance);

        Assert.Same(normals, raster.Image(((LightEffect)Bevel(90).Above).Normals));
        Assert.Equal(0, Average(afresh, again));
    }

    [Fact]
    public void Moving_the_view_by_whole_pixels_never_draws_a_look_again()
    {
        using var kept = new LookPictures();
        for (var pan = 0; pan < 40; pan++)
        {
            using var _ = Paint(Bevel(120), new Sources(kept, null), 2.13, pan);
        }

        Assert.Equal(1, kept.Drawn);
    }

    [Fact]
    public void Every_kind_of_effect_names_the_pictures_it_is_made_from()
    {
        foreach (var kind in typeof(Effect).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Effect)) && !t.IsAbstract))
        {
            var pictures = kind.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First().GetParameters();
            var made = Activator.CreateInstance(kind, [.. pictures.Select(p => p.ParameterType switch
            {
                var t when t == typeof(Effect) => new SolidEffect(new RgbColour((byte)p.Position, 0, 0)),
                var t when t == typeof(Colour) => RgbColour.Black,
                var t when t == typeof(LookShape) => LayerShape.Instance,
                var t when t == typeof(LookPoints) => NoPoints.Instance,
                var t when t.IsValueType => Activator.CreateInstance(t),
                _ => null,
            })])!;

            // And those that may be left out, which aren't part of making one.
            var optional = kind.GetProperties().Where(p => p.PropertyType == typeof(Effect) && pictures.All(q => q.Name != p.Name)).ToList();
            foreach (var picture in optional)
            {
                picture.SetValue(made, new SolidEffect(RgbColour.White));
            }

            Assert.Equal(pictures.Count(p => p.ParameterType == typeof(Effect)) + optional.Count, EffectTree.Inputs((Effect)made).Count);
        }
    }

    private sealed class Sources(LookPictures? kept, LiveLooks.Pass? live) : IRenderSources
    {
        public LaidOutText? Text(TextOp text) => null;

        public SourceImage? Asset(string asset) => null;

        public SourceImage? Art(CardId card) => null;

        public LookPictures? Looks => kept;

        public LiveLooks.Pass? Live => live;
    }
}
