using SkiaSharp;

namespace Hammock.Spikes.LookGraph;

/// <summary>Which parts of the look to draw: all of them, or one at a time for the resolution check.</summary>
[Flags]
internal enum Parts
{
    Base = 0,
    Shadow = 1,
    Bevel = 2,
    Wear = 4,
    GradientMap = 8,
    All = Shadow | Bevel | Wear | GradientMap,
}

/// <summary>How the slow parts are drawn: Skia's built-in filters, or SkSL and a baked noise tile.</summary>
internal enum Engine
{
    Filters,
    Sksl,
}

/// <summary>
/// One poker card drawn in points (1/72 in), with a per-card look built from Skia's building blocks. Every size is in
/// points or mm, never pixels: the canvas is scaled to the resolution, and the filters follow its matrix.
/// </summary>
internal sealed class Look : IDisposable
{
    public const float Mm = 72f / 25.4f;
    public static readonly float Width = 63 * Mm;
    public static readonly float Height = 88 * Mm;

    private const string GradientMapSksl = """
        uniform shader image;
        uniform half4 dark;
        uniform half4 light;
        half4 main(float2 p) {
            half4 c = image.eval(p);
            half a = c.a;
            half3 rgb = a > 0 ? c.rgb / a : half3(0);
            half l = dot(rgb, half3(0.299, 0.587, 0.114));
            return half4(mix(dark.rgb, light.rgb, smoothstep(0.1, 0.9, l)) * a, a);
        }
        """;

    private const string BevelSksl = """
        uniform shader height;   // the blurred alpha of the layer
        uniform float spacing;   // sample distance, in points
        uniform float depth;     // how steep, in points of height per unit of alpha
        uniform float3 light;    // towards the light, normalized
        half4 main(float2 p) {
            float l = height.eval(p - float2(spacing, 0)).a;
            float r = height.eval(p + float2(spacing, 0)).a;
            float u = height.eval(p - float2(0, spacing)).a;
            float d = height.eval(p + float2(0, spacing)).a;
            float3 n = normalize(float3((l - r) * depth / (2 * spacing), (u - d) * depth / (2 * spacing), 1));
            half s = half(clamp(0.5 + (dot(n, light) - light.z) * 1.2, 0, 1));
            return half4(s, s, s, 1);
        }
        """;

    // A noise tile, baked once: TileMm square, TilePixels across, stitched so it repeats without seams.
    private const float TileMm = 30;
    private const int TilePixels = 384;

    private readonly SKRuntimeEffect _gradientMap;
    private readonly SKRuntimeEffect _bevel;
    private readonly SKImage _noiseTile;
    private readonly SKImage _turbulenceTile;
    private readonly SKTypeface _bold;

    public Engine Engine { get; set; } = Engine.Filters;

    public Look(string fontFolder)
    {
        _gradientMap = SKRuntimeEffect.CreateShader(GradientMapSksl, out var errors)
            ?? throw new InvalidOperationException("SkSL didn't compile: " + errors);
        _bevel = SKRuntimeEffect.CreateShader(BevelSksl, out errors)
            ?? throw new InvalidOperationException("SkSL didn't compile: " + errors);
        _noiseTile = Bake(SKShader.CreatePerlinNoiseFractalNoise(0.09f / (TilePixels / (TileMm * Mm)), 0.09f / (TilePixels / (TileMm * Mm)), 3, 1, new SKSizeI(TilePixels, TilePixels)));
        _turbulenceTile = Bake(SKShader.CreatePerlinNoiseTurbulence(0.05f / (TilePixels / (TileMm * Mm)), 0.05f / (TilePixels / (TileMm * Mm)), 4, 101, new SKSizeI(TilePixels, TilePixels)));
        var font = Path.Combine(fontFolder, "SourceSerif4-Bold.ttf");
        _bold = File.Exists(font) ? SKTypeface.FromFile(font) : SKTypeface.Default;
    }

    /// <summary>Card <paramref name="card"/> at <paramref name="ppi"/>, with <paramref name="parts"/> of its look.</summary>
    public SKImage Render(int card, float ppi, Parts parts = Parts.All, float shadowBlurPt = 2.2f)
    {
        var scale = ppi / 72f;
        var info = new SKImageInfo((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(Height * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        Draw(canvas, card, scale, parts, shadowBlurPt);
        return surface.Snapshot();
    }

    /// <summary>Everything under the name, as a picture: what a per-layer cache would keep while the name's shadow changes.</summary>
    public SKImage RenderBelowName(int card, float ppi, Parts parts = Parts.All)
    {
        var scale = ppi / 72f;
        var info = new SKImageInfo((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(Height * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(scale);
        DrawBelowName(surface.Canvas, card, scale, parts);
        return surface.Snapshot();
    }

    /// <summary>A frame from the cache: the kept picture, and only the name drawn again.</summary>
    public SKImage RenderFromCache(SKImage below, int card, float ppi, float shadowBlurPt)
    {
        var scale = ppi / 72f;
        using var surface = SKSurface.Create(new SKImageInfo(below.Width, below.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.DrawImage(below, 0, 0);
        surface.Canvas.Scale(scale);
        DrawName(surface.Canvas, card, Parts.All, shadowBlurPt);
        return surface.Snapshot();
    }

    private void Draw(SKCanvas canvas, int card, float scale, Parts parts, float shadowBlurPt)
    {
        DrawBelowName(canvas, card, scale, parts);
        DrawName(canvas, card, parts, shadowBlurPt);
    }

    private void DrawBelowName(SKCanvas canvas, int card, float scale, Parts parts)
    {
        var hue = card * 47 % 360;
        var colour = SKColor.FromHsl(hue, 55, 45);
        var pale = SKColor.FromHsl(hue, 45, 85);

        // Background.
        using (var bg = new SKPaint { IsAntialias = true })
        {
            bg.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, Height), [pale, colour], SKShaderTileMode.Clamp);
            canvas.DrawRoundRect(new SKRect(0, 0, Width, Height), 3 * Mm, 3 * Mm, bg);
        }

        // Art: a procedural picture drawn offscreen at the device resolution, then through an SkSL gradient map.
        var art = new SKRect(6 * Mm, 14 * Mm, Width - (6 * Mm), 50 * Mm);
        DrawArt(canvas, art, card, scale, parts.HasFlag(Parts.GradientMap), colour, pale);

        // Frame: a ring, bevelled with light from the alpha as height, worn by noise seeded per card.
        using (var frame = new SKPath { FillType = SKPathFillType.EvenOdd })
        {
            frame.AddRoundRect(new SKRect(1.5f * Mm, 1.5f * Mm, Width - (1.5f * Mm), Height - (1.5f * Mm)), 3 * Mm, 3 * Mm);
            frame.AddRoundRect(new SKRect(4.5f * Mm, 4.5f * Mm, Width - (4.5f * Mm), Height - (4.5f * Mm)), 1.5f * Mm, 1.5f * Mm);
            if (Engine == Engine.Sksl)
            {
                DrawFrameSksl(canvas, frame, card, scale, parts, colour);
            }
            else
            {
                using var paint = new SKPaint { IsAntialias = true, Color = colour };
                paint.ImageFilter = FrameFilter(card, parts);
                canvas.DrawPath(frame, paint);
            }
        }
    }

    private void DrawName(SKCanvas canvas, int card, Parts parts, float shadowBlurPt)
    {
        // Name, with a drop shadow: alpha → offset → blur → colour → behind.
        using (var font = new SKFont(_bold, 13))
        using (var name = new SKPaint { IsAntialias = true, Color = SKColors.White })
        {
            if (parts.HasFlag(Parts.Shadow))
            {
                using var offset = SKImageFilter.CreateOffset(0.8f, 1.2f);
                using var blur = SKImageFilter.CreateBlur(shadowBlurPt, shadowBlurPt, offset);
                using var tint = SKColorFilter.CreateBlendMode(new SKColor(0, 0, 0, 170), SKBlendMode.SrcIn);
                using var shadow = SKImageFilter.CreateColorFilter(tint, blur);
                name.ImageFilter = SKImageFilter.CreateMerge(shadow, null);
            }

            canvas.DrawText($"Card {card + 1}", 7 * Mm, 10.5f * Mm, SKTextAlign.Left, font, name);
        }
    }

    // The same frame with SkSL lighting and the baked noise tile, drawn in a layer: colour, bevel shading overlaid
    // inside the shape, then the wear cut out.
    private void DrawFrameSksl(SKCanvas canvas, SKPath frame, int card, float scale, Parts parts, SKColor colour)
    {
        canvas.SaveLayer();
        using (var paint = new SKPaint { IsAntialias = true, Color = colour })
        {
            canvas.DrawPath(frame, paint);
        }

        if (parts.HasFlag(Parts.Bevel))
        {
            // The height: the shape's alpha, blurred, drawn offscreen at the device resolution over the frame's bounds.
            var bounds = frame.Bounds;
            bounds.Inflate(2, 2);
            var w = (int)Math.Ceiling(bounds.Width * scale);
            var h = (int)Math.Ceiling(bounds.Height * scale);
            using var offscreen = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul));
            offscreen.Canvas.Scale(scale);
            offscreen.Canvas.Translate(-bounds.Left, -bounds.Top);
            using (var blur = new SKPaint { IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.2f) })
            {
                offscreen.Canvas.DrawPath(frame, blur);
            }

            using var height = offscreen.Snapshot();
            var local = SKMatrix.CreateTranslation(bounds.Left, bounds.Top).PreConcat(SKMatrix.CreateScale(1 / scale, 1 / scale));
            using var heightShader = height.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear), local);
            const float Elevation = 0.6f;
            var uniforms = new SKRuntimeEffectUniforms(_bevel)
            {
                ["spacing"] = 0.35f,
                ["depth"] = 2.5f,
                ["light"] = new[] { -MathF.Cos(Elevation) * 0.7071f, -MathF.Cos(Elevation) * 0.7071f, MathF.Sin(Elevation) },
            };
            var children = new SKRuntimeEffectChildren(_bevel) { ["height"] = heightShader };
            using var shading = _bevel.ToShader(uniforms, children);
            using var paint = new SKPaint { IsAntialias = true, Shader = shading, BlendMode = SKBlendMode.Overlay };
            canvas.DrawPath(frame, paint);
        }

        if (parts.HasFlag(Parts.Wear))
        {
            using var noise = NoiseShader(_noiseTile, card);
            using var spots = SKColorFilter.CreateColorMatrix([0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 14, 0, 0, 0, -8.6f]);
            using var mask = noise.WithColorFilter(spots);
            using var paint = new SKPaint { Shader = mask, BlendMode = SKBlendMode.DstOut };
            canvas.DrawRect(frame.Bounds, paint);
        }

        canvas.Restore();
    }

    // The baked tile, in points, shifted and turned by the card's seed so every card wears differently.
    private static SKShader NoiseShader(SKImage tile, int card)
    {
        var random = new Random(card + 1);
        var size = TileMm * Mm;
        var local = SKMatrix.CreateRotationDegrees(random.Next(4) * 90, size / 2, size / 2)
            .PostConcat(SKMatrix.CreateTranslation((float)random.NextDouble() * size, (float)random.NextDouble() * size))
            .PreConcat(SKMatrix.CreateScale(size / TilePixels, size / TilePixels));
        return tile.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, new SKSamplingOptions(SKFilterMode.Linear), local);
    }

    private static SKImage Bake(SKShader noise)
    {
        using (noise)
        using (var surface = SKSurface.Create(new SKImageInfo(TilePixels, TilePixels, SKColorType.Rgba8888, SKAlphaType.Premul)))
        using (var paint = new SKPaint { Shader = noise })
        {
            surface.Canvas.DrawRect(0, 0, TilePixels, TilePixels, paint);
            return surface.Snapshot();
        }
    }

    private static SKImageFilter? FrameFilter(int card, Parts parts)
    {
        SKImageFilter? look = null; // null: the layer itself
        if (parts.HasFlag(Parts.Bevel))
        {
            // Height from the blurred alpha, lit from the top left; flat ground mapped to neutral grey, then overlaid on
            // the layer and kept inside it.
            using var height = SKImageFilter.CreateBlur(1.2f, 1.2f);
            const float Elevation = 0.6f;
            var light = new SKPoint3(-MathF.Cos(Elevation) * 0.7f, -MathF.Cos(Elevation) * 0.7f, MathF.Sin(Elevation));
            using var lit = SKImageFilter.CreateDistantLitDiffuse(light, SKColors.White, 2.5f, 1f, height);
            var k = 0.5f / MathF.Sin(Elevation);
            using var neutral = SKColorFilter.CreateColorMatrix([k, 0, 0, 0, 0, 0, k, 0, 0, 0, 0, 0, k, 0, 0, 0, 0, 0, 0, 1]);
            using var shading = SKImageFilter.CreateColorFilter(neutral, lit);
            using var overlaid = SKImageFilter.CreateBlendMode(SKBlendMode.Overlay, null, shading);
            look = SKImageFilter.CreateBlendMode(SKBlendMode.DstIn, overlaid, null);
        }

        if (parts.HasFlag(Parts.Wear))
        {
            // Fractal noise seeded by the card, made into sparse spots, cut out of the frame.
            using var noise = SKShader.CreatePerlinNoiseFractalNoise(0.09f, 0.09f, 3, card + 1);
            using var noiseImage = SKImageFilter.CreateShader(noise, false);
            using var spots = SKColorFilter.CreateColorMatrix([0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 14, 0, 0, 0, -8.6f]);
            using var mask = SKImageFilter.CreateColorFilter(spots, noiseImage);
            var worn = SKImageFilter.CreateBlendMode(SKBlendMode.DstOut, look, mask);
            look?.Dispose();
            look = worn;
        }

        return look;
    }

    private void DrawArt(SKCanvas canvas, SKRect art, int card, float scale, bool gradientMap, SKColor dark, SKColor light)
    {
        // The "layer drawn to an offscreen image" an SkSL node receives.
        var width = (int)Math.Ceiling(art.Width * scale);
        var height = (int)Math.Ceiling(art.Height * scale);
        using var offscreen = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var o = offscreen.Canvas;
        o.Scale(scale);
        using (var sky = new SKPaint { IsAntialias = true })
        {
            sky.Shader = SKShader.CreateRadialGradient(new SKPoint(art.Width * 0.3f, art.Height * 0.35f), art.Width * 0.7f,
                [SKColors.White, new SKColor(70, 90, 140), SKColors.Black], SKShaderTileMode.Clamp);
            o.DrawRect(0, 0, art.Width, art.Height, sky);
            using var clouds = Engine == Engine.Sksl ? NoiseShader(_turbulenceTile, card + 100) : SKShader.CreatePerlinNoiseTurbulence(0.05f, 0.08f, 4, card + 101);
            using var cloudPaint = new SKPaint { Shader = clouds, BlendMode = SKBlendMode.Screen };
            o.DrawRect(0, 0, art.Width, art.Height, cloudPaint);
        }

        using var image = offscreen.Snapshot();
        using var imageShader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp,
            new SKSamplingOptions(SKFilterMode.Linear), SKMatrix.CreateScale(1 / scale, 1 / scale));
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Save();
        canvas.Translate(art.Left, art.Top);
        if (gradientMap)
        {
            var uniforms = new SKRuntimeEffectUniforms(_gradientMap)
            {
                ["dark"] = new[] { dark.Red / 255f * 0.4f, dark.Green / 255f * 0.4f, dark.Blue / 255f * 0.4f, 1f },
                ["light"] = new[] { light.Red / 255f, light.Green / 255f, light.Blue / 255f, 1f },
            };
            var children = new SKRuntimeEffectChildren(_gradientMap) { ["image"] = imageShader };
            paint.Shader = _gradientMap.ToShader(uniforms, children);
        }
        else
        {
            paint.Shader = imageShader;
        }

        canvas.DrawRect(0, 0, art.Width, art.Height, paint);
        canvas.Restore();
    }

    public void Dispose()
    {
        _gradientMap.Dispose();
        _bevel.Dispose();
        _noiseTile.Dispose();
        _turbulenceTile.Dispose();
        _bold.Dispose();
    }
}
