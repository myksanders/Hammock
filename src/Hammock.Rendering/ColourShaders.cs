using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The colour nodes as SkSL colour filters (ADR 0047): a few lines of maths run for every pixel. Colours are worked on
/// as picture editors do, in the picture's own (sRGB-encoded) values, and brightness is Rec. 709 luma. Each effect is
/// compiled once.
/// </summary>
internal static class ColourShaders
{
    // Shared by every filter: luma, and the colour without its coverage and back.
    private const string Common = """
        half luma(half3 c) { return dot(c, half3(0.2126, 0.7152, 0.0722)); }
        """;

    private static readonly Lazy<SKRuntimeEffect> ThresholdEffect = new(() => Compile("""
        uniform half level;
        half4 main(half4 c) {
            half4 u = unpremul(c);
            half v = luma(u.rgb) >= level ? 1 : 0;
            return half4(v, v, v, 1) * u.a;
        }
        """));

    private static readonly Lazy<SKRuntimeEffect> LevelsEffect = new(() => Compile("""
        uniform half black;
        uniform half white;
        uniform half gamma;
        half4 main(half4 c) {
            half4 u = unpremul(c);
            half3 v = saturate((u.rgb - black) / max(white - black, 0.001));
            v = pow(v, half3(1 / gamma));
            return half4(v * u.a, u.a);
        }
        """));

    // Each part lifts its own tones most: a smooth bump a quarter wide around a quarter, a half and three quarters.
    private static readonly Lazy<SKRuntimeEffect> CurvesEffect = new(() => Compile("""
        uniform half shadows;
        uniform half midtones;
        uniform half highlights;
        half bump(half x, half centre) {
            half d = (x - centre) / 0.25;
            half b = max(0, 1 - d * d);
            return 0.25 * b * b;
        }
        half tone(half x) {
            return saturate(x + shadows * bump(x, 0.25) + midtones * bump(x, 0.5) + highlights * bump(x, 0.75));
        }
        half4 main(half4 c) {
            half4 u = unpremul(c);
            return half4(half3(tone(u.r), tone(u.g), tone(u.b)) * u.a, u.a);
        }
        """));

    private static readonly Lazy<SKRuntimeEffect> HueSaturationEffect = new(() => Compile("""
        uniform half hue;
        uniform half saturation;
        uniform half brightness;
        half3 toHsl(half3 c) {
            half hi = max(c.r, max(c.g, c.b));
            half lo = min(c.r, min(c.g, c.b));
            half l = (hi + lo) / 2;
            half d = hi - lo;
            if (d < 0.0001) { return half3(0, 0, l); }
            half s = l > 0.5 ? d / (2 - hi - lo) : d / (hi + lo);
            half h = hi == c.r ? (c.g - c.b) / d + (c.g < c.b ? 6 : 0)
                   : hi == c.g ? (c.b - c.r) / d + 2
                   : (c.r - c.g) / d + 4;
            return half3(h / 6, s, l);
        }
        half channel(half p, half q, half t) {
            t = fract(t);
            if (t < 1.0 / 6) { return p + (q - p) * 6 * t; }
            if (t < 0.5) { return q; }
            if (t < 2.0 / 3) { return p + (q - p) * (2.0 / 3 - t) * 6; }
            return p;
        }
        half3 toRgb(half3 hsl) {
            if (hsl.y < 0.0001) { return half3(hsl.z); }
            half q = hsl.z < 0.5 ? hsl.z * (1 + hsl.y) : hsl.z + hsl.y - hsl.z * hsl.y;
            half p = 2 * hsl.z - q;
            return half3(channel(p, q, hsl.x + 1.0 / 3), channel(p, q, hsl.x), channel(p, q, hsl.x - 1.0 / 3));
        }
        half4 main(half4 c) {
            half4 u = unpremul(c);
            half3 hsl = toHsl(u.rgb);
            hsl.x = fract(hsl.x + hue / 360);
            hsl.y = saturation >= 0 ? hsl.y + (1 - hsl.y) * saturation : hsl.y * (1 + saturation);
            hsl.z = brightness >= 0 ? hsl.z + (1 - hsl.z) * brightness : hsl.z * (1 + brightness);
            return half4(saturate(toRgb(saturate(hsl))) * u.a, u.a);
        }
        """));

    private static readonly Lazy<SKRuntimeEffect> GradientMapEffect = new(() => Compile("""
        uniform half4 shadows;
        uniform half4 midtones;
        uniform half4 highlights;
        half4 main(half4 c) {
            half4 u = unpremul(c);
            half y = luma(u.rgb);
            half4 m = y < 0.5 ? mix(shadows, midtones, y * 2) : mix(midtones, highlights, y * 2 - 1);
            return half4(m.rgb * m.a, m.a) * u.a;
        }
        """));

    // A normal map (each channel −1 to 1 as 0 to 1) lit from the direction "light" points to.
    private static readonly Lazy<SKRuntimeEffect> LightEffect = new(() => Compile("""
        uniform half3 light;
        uniform half4 colour;
        uniform half part;
        half4 main(half4 c) {
            half4 u = unpremul(c);
            half3 n = u.rgb * 2 - 1;
            half lit = length(n) > 0.001 ? saturate(dot(normalize(n), light)) : 0;
            if (part < 0.5) {
                half a = u.a * colour.a;
                return half4(colour.rgb * lit * a, a);
            }
            // A flat point is lit by the light's height alone; highlights are what is lit more, shadows less.
            half level = light.z;
            half amount = part < 1.5 ? saturate((lit - level) / max(1 - level, 0.001)) : saturate((level - lit) / max(level, 0.001));
            half a = u.a * colour.a * amount;
            return half4(colour.rgb * a, a);
        }
        """));

    private static readonly Lazy<SKRuntimeEffect> BrightnessEffect = new(() => Compile("""
        half4 main(half4 c) {
            half4 u = unpremul(c);
            return half4(0, 0, 0, luma(u.rgb) * u.a);
        }
        """));

    private static readonly Lazy<SKRuntimeEffect> WhiteEffect = new(() => Compile("half4 main(half4 c) { return half4(luma(c.rgb)); }"));

    private static readonly Lazy<SKRuntimeEffect> AmountEffect = new(() => Compile("half4 main(half4 c) { return half4(c.rgb, c.r); }"));

    // Middle grey leaves what is beneath as it is and white doubles it; where nothing covers, nothing changes.
    private static readonly Lazy<SKRuntimeEffect> LitEffect = new(() =>
        SKRuntimeEffect.CreateBlender("half4 main(half4 light, half4 below) { return half4(min(below.rgb * (1 - light.a + 2 * light.rgb), below.aaa), below.a); }", out var errors)
            ?? throw new InvalidOperationException($"A blender doesn't compile: {errors}"));

    /// <summary>Lays a <see cref="Hammock.Evaluation.Looks.FinishLight"/> on the colours beneath: they are multiplied by twice its colour.</summary>
    public static SKBlender Lit() => LitEffect.Value.ToBlender();

    /// <summary>Brightness times coverage, as coverage in white: how much of a finish a picture brings (ADR 0062).</summary>
    public static SKColorFilter BrightnessAsWhite() => Make(WhiteEffect.Value, _ => { });

    /// <summary>A grey, premultiplied, covering only as much as it is light: what brings a finish without hiding any.</summary>
    public static SKColorFilter AmountAsCoverage() => Make(AmountEffect.Value, _ => { });

    public static SKColorFilter Threshold(double level) =>
        Make(ThresholdEffect.Value, u => u["level"] = (float)level);

    public static SKColorFilter Levels(double black, double white, double gamma) =>
        Make(LevelsEffect.Value, u =>
        {
            u["black"] = (float)black;
            u["white"] = (float)white;
            u["gamma"] = (float)gamma;
        });

    public static SKColorFilter Curves(double shadows, double midtones, double highlights) =>
        Make(CurvesEffect.Value, u =>
        {
            u["shadows"] = (float)shadows;
            u["midtones"] = (float)midtones;
            u["highlights"] = (float)highlights;
        });

    public static SKColorFilter HueSaturation(double hue, double saturation, double brightness) =>
        Make(HueSaturationEffect.Value, u =>
        {
            u["hue"] = (float)hue;
            u["saturation"] = (float)saturation;
            u["brightness"] = (float)brightness;
        });

    /// <summary>A gradient map between three colours given unpremultiplied, as the screen shows them.</summary>
    public static SKColorFilter GradientMap(SKColor shadows, SKColor midtones, SKColor highlights) =>
        Make(GradientMapEffect.Value, u =>
        {
            u["shadows"] = Floats(shadows);
            u["midtones"] = Floats(midtones);
            u["highlights"] = Floats(highlights);
        });

    /// <summary>
    /// A normal map lit from <paramref name="angle"/> degrees round from the right, anticlockwise, and
    /// <paramref name="altitude"/> degrees above, in <paramref name="colour"/> (unpremultiplied).
    /// </summary>
    public static SKColorFilter Light(double angle, double altitude, SKColor colour, LightPart part = LightPart.All)
    {
        var (a, h) = (angle * Math.PI / 180, altitude * Math.PI / 180);
        return Make(LightEffect.Value, u =>
        {
            u["light"] = new[] { (float)(Math.Cos(a) * Math.Cos(h)), (float)(Math.Sin(a) * Math.Cos(h)), (float)Math.Sin(h) };
            u["colour"] = Floats(colour);
            u["part"] = (float)(int)part;
        });
    }

    /// <summary>Colours turned over, coverage kept: a colour matrix, which works on colours without their coverage.</summary>
    public static SKColorFilter Invert() => SKColorFilter.CreateColorMatrix(
    [
        -1, 0, 0, 0, 1,
        0, -1, 0, 0, 1,
        0, 0, -1, 0, 1,
        0, 0, 0, 1, 0,
    ]);

    /// <summary>Brightness times coverage, as coverage in black: a picture's brightness to mask with.</summary>
    public static SKColorFilter BrightnessAsCoverage() => Make(BrightnessEffect.Value, _ => { });

    private static float[] Floats(SKColor c) => [c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f];

    private static SKRuntimeEffect Compile(string body) =>
        SKRuntimeEffect.CreateColorFilter(Common + "\n" + body, out var errors)
            ?? throw new InvalidOperationException($"A colour filter doesn't compile: {errors}");

    private static SKColorFilter Make(SKRuntimeEffect effect, Action<SKRuntimeEffectUniforms> set)
    {
        var uniforms = new SKRuntimeEffectUniforms(effect);
        set(uniforms);
        return effect.ToColorFilter(uniforms);
    }
}
