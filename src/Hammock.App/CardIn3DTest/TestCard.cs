using Avalonia.Platform;
using SkiaSharp;

namespace Hammock.App.CardIn3DTest;

/// <summary>The sample card and the shader that draws it tilted (spikes/CardIn3D).</summary>
internal sealed class TestCard : IDisposable
{
    private readonly SKRuntimeEffect _effect;
    private readonly SKShader[] _maps;

    private TestCard(SKRuntimeEffect effect, SKShader[] maps) => (_effect, _maps) = (effect, maps);

    /// <summary>Reads and compiles it; <paramref name="error"/> says why it couldn't.</summary>
    public static TestCard? Load(out string? error)
    {
        using var reader = new StreamReader(Open("card.sksl"));
        var effect = SKRuntimeEffect.CreateShader(reader.ReadToEnd(), out error);
        return effect is null ? null : new TestCard(effect, [Map("colour.png"), Map("pack.png"), Map("normal.png")]);
    }

    /// <summary>Draws it over <paramref name="size"/> pixels; the canvas must be at one unit a pixel.</summary>
    public void Draw(SKCanvas canvas, SKSizeI size, float turn, float nod, float kind)
    {
        using var uniforms = new SKRuntimeEffectUniforms(_effect)
        {
            ["view"] = new[] { (float)size.Width, size.Height },
            ["tilt"] = new[] { turn, nod },
            ["kind"] = kind,
        };
        using var children = new SKRuntimeEffectChildren(_effect) { ["colour"] = _maps[0], ["pack"] = _maps[1], ["norm"] = _maps[2] };
        using var shader = _effect.ToShader(uniforms, children);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(SKRect.Create(size.Width, size.Height), paint);
    }

    public void Dispose()
    {
        foreach (var map in _maps)
        {
            map.Dispose();
        }

        _effect.Dispose();
    }

    private static SKShader Map(string name)
    {
        using var data = SKData.Create(Open(name));
        using var file = SKImage.FromEncodedData(data);
        using var image = file.ToRasterImage(ensurePixelData: true);
        return image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    private static Stream Open(string name) => AssetLoader.Open(new Uri($"avares://Hammock/CardIn3DTest/{name}"));
}
