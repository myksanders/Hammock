using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Hammock.Spikes.TextLayout.Render;

public enum Face
{
    Regular,
    Bold,
    Italic,
    BoldItalic,
}

/// <summary>One font file, opened once for both Skia (drawing) and HarfBuzz (shaping).</summary>
public sealed class FontFile : IDisposable
{
    public FontFile(string path)
    {
        Path = path;
        Typeface = SKTypeface.FromFile(path) ?? throw new InvalidOperationException($"Cannot load font {path}");
        using var blob = HB.Blob.FromFile(path);
        HbFace = new HB.Face(blob, 0);
        UnitsPerEm = HbFace.UnitsPerEm;
        HbFont = new HB.Font(HbFace);
        HbFont.SetScale(UnitsPerEm, UnitsPerEm);
    }

    public string Path { get; }
    public SKTypeface Typeface { get; }
    public HB.Face HbFace { get; }
    public HB.Font HbFont { get; }
    public int UnitsPerEm { get; }
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public bool HasGlyph(int codepoint) => Typeface.ContainsGlyph(codepoint);

    public void Dispose()
    {
        HbFont.Dispose();
        HbFace.Dispose();
        Typeface.Dispose();
    }
}

/// <summary>
/// The fonts a template uses: one file per face, plus fallback fonts tried per character
/// (that is how Arabic or Japanese text inside a Latin template still renders).
/// Fonts come from files, never from system lookup, so output is identical on every machine.
/// </summary>
public sealed class FontLibrary : IDisposable
{
    private readonly Dictionary<Face, FontFile> _faces;
    private readonly List<FontFile> _fallbacks;

    public FontLibrary(IReadOnlyDictionary<Face, string> faces, IEnumerable<string> fallbacks)
    {
        _faces = faces.ToDictionary(kv => kv.Key, kv => new FontFile(kv.Value));
        _fallbacks = fallbacks.Where(File.Exists).Select(p => new FontFile(p)).ToList();
    }

    public FontFile Primary(Face face) => _faces[face];

    public IReadOnlyList<FontFile> AllFiles => [.. _faces.Values, .. _fallbacks];

    public FontFile Resolve(Face face, int codepoint)
    {
        var primary = _faces[face];
        if (primary.HasGlyph(codepoint) || char.IsWhiteSpace((char)Math.Min(codepoint, char.MaxValue)))
        {
            return primary;
        }

        return _fallbacks.FirstOrDefault(f => f.HasGlyph(codepoint)) ?? primary;
    }

    public void Dispose()
    {
        foreach (var f in AllFiles)
        {
            f.Dispose();
        }
    }
}
