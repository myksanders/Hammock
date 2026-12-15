using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Text;

/// <summary>A text box on the card and its fitting limits. All sizes in points.</summary>
public sealed record TextFrameSpec(
    SKRect Bounds,
    float MaxSize,
    float MinSize,
    float Leading = 1.16f,
    bool SingleLine = false,
    bool CenterVertically = true);

/// <summary>What a layout route produced: drawing operations plus the facts preflight needs.</summary>
public sealed record TextFrameResult(IReadOnlyList<DrawOp> Ops, float FontSize, bool Overset, int LineCount);

/// <summary>Both Phase 0 routes implement this, so they can be compared on identical input.</summary>
public interface ITextLayoutRoute
{
    string Name { get; }
    TextFrameResult Layout(IReadOnlyList<RichParagraph> paragraphs, TextFrameSpec spec);
}

/// <summary>How each text role looks. In Hammock proper this comes from the project's character styles.</summary>
public static class RoleStyles
{
    public static Face FaceOf(CharStyle s) => (s.Bold, s.Italic) switch
    {
        (true, true) => Face.BoldItalic,
        (true, false) => Face.Bold,
        (false, true) => Face.Italic,
        _ => Face.Regular,
    };

    /// <summary>Body text is 100% K: pure black ink only, the print-correct default for small text.</summary>
    public static Ink ColorOf(CharStyle s) => s.Role switch
    {
        TextRole.Reminder => new CmykInk(0, 0, 0, 0.7f),
        TextRole.CardReference => new CmykInk(1, 0.75f, 0, 0.2f),
        TextRole.BrokenCardReference => new CmykInk(0, 1, 1, 0.1f),
        TextRole.Flavor or TextRole.Attribution => new CmykInk(0, 0, 0, 0.85f),
        _ => CmykInk.Black,
    };

    /// <summary>Inline symbols are sized relative to the text size and centred on the lowercase height.</summary>
    public const float SymbolEm = 0.9f;
    public const float SymbolPadEm = 0.05f;
    public const float SymbolCenterAboveBaselineEm = 0.33f;
}

/// <summary>Shared fitting loop: largest size between Min and Max that fits; else Min and overset.</summary>
public static class FitLoop
{
    public static TextFrameResult Fit(TextFrameSpec spec, Func<float, (TextFrameResult Result, bool Fits)> layoutAt)
    {
        var (atMax, fitsMax) = layoutAt(spec.MaxSize);
        if (fitsMax)
        {
            return atMax;
        }

        var (atMin, fitsMin) = layoutAt(spec.MinSize);
        if (!fitsMin)
        {
            return atMin with { Overset = true };
        }

        float lo = spec.MinSize, hi = spec.MaxSize;
        var best = atMin;
        while (hi - lo > 0.05f)
        {
            var mid = (lo + hi) / 2;
            var (r, fits) = layoutAt(mid);
            if (fits)
            {
                lo = mid;
                best = r;
            }
            else
            {
                hi = mid;
            }
        }

        return best;
    }
}
