using Avalonia.Headless.XUnit;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Tests.Shared;
using static Hammock.Text.Tests.Fonts;

namespace Hammock.Text.Tests;

/// <summary>
/// A reference card of text frames, laid out by the engine and drawn by the renderer, compared with its approved
/// picture (ADR 0018): a change in how text sets or draws shows up here.
/// </summary>
public sealed class TextGoldenTests
{
    [AvaloniaFact]
    public void The_text_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var red = new CmykColour(0, 90, 85, 0);
        var frame = (double x, double y, double w, double h, string text, TextStyle style) =>
            (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1, RichText.Of(text), style, Pt(w), Pt(h));
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));

        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 26),
            frame(12, 12, 155, 26, "Ember Drake", new TextStyle(Petch, Pt(16), ink, TextAlignment.Centre, VerticalAlignment.Middle, Weight: TextStyle.Bold)),
            outline(12, 44, 155, 16),
            frame(12, 44, 155, 16, "A name far too long for its frame", new TextStyle(Petch, Pt(12), red, VerticalAlignment: VerticalAlignment.Middle, MinimumSize: Pt(5), Weight: 600)),
            outline(12, 66, 155, 92),
            frame(12, 66, 155, 92, "When this enters play, deal 2 damage to each other unit.\nGuard: units next to it can't be attacked.", new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3)),
            outline(12, 162, 155, 40),
            frame(12, 162, 155, 40, "\u201CNo fire burns forever, but this one tries.\u201D", new TextStyle(PlexMono, Pt(7.5), ink, TextAlignment.Right, VerticalAlignment.Bottom, Italic: true)),
            outline(12, 206, 60, 20),
            frame(12, 206, 60, 20, "Overset text that cannot fit and may not shrink", new TextStyle(PlexMono, Pt(8), ink)),
            outline(130, 206, 37, 20),
            frame(130, 206, 37, 20, "12", new TextStyle(Petch, Pt(14), ink, TextAlignment.Right, VerticalAlignment.Middle, Weight: TextStyle.Bold)),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("text-reference", image);
    }

    [AvaloniaFact]
    public void The_rich_text_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var frame = (double x, double y, double w, double h, string markdown, TextStyle style) =>
            (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1, new RichText([.. CardMarkdown.Read(markdown)]), style, Pt(w), Pt(h));
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));

        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 60),
            frame(12, 12, 155, 60, "Gain **+5 ATK** and *1 Movement*, or gain ***+5 Movement*** and +1 ATK. ~~Discard~~ your hand.", new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3)),
            outline(12, 78, 155, 30),
            frame(12, 78, 155, 30, "When *this* enters play\\\ndraw **two** cards.", new TextStyle(PlexMono, Pt(8), ink, TextAlignment.Centre, VerticalAlignment.Middle)),
            outline(12, 114, 155, 40),
            frame(12, 114, 155, 40, "\u201CWhy do I have to *choose*?\u201D", new TextStyle(PlexMono, Pt(8), ink, TextAlignment.Right, VerticalAlignment.Bottom, Italic: true)),
            outline(12, 160, 155, 22),
            frame(12, 160, 155, 22, "**Shrinks** together: *every* run of this sentence gets smaller to fit the frame.", new TextStyle(Petch, Pt(10), ink, MinimumSize: Pt(4), Weight: 500)),
            outline(12, 188, 155, 30),
            frame(12, 188, 155, 30, "Strong in a **bold** frame, and a `**code**` span", new TextStyle(Petch, Pt(9), ink, Weight: TextStyle.Bold)),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("rich-text-reference", image);
    }

    private sealed class EngineSources(TextEngine engine) : IRenderSources
    {
        public SourceImage? Asset(string asset) => null;

        public SourceImage? Art(CardId card) => null;

        public LaidOutText? Text(TextOp text) => engine.Layout(text);
    }
}
