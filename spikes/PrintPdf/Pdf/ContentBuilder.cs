using System.Text;
using SkiaSharp;
using static Hammock.Spikes.PrintPdf.Pdf.PdfFile;

namespace Hammock.Spikes.PrintPdf.Pdf;

/// <summary>Writes PDF page-description operators. One instance per page content stream.</summary>
public sealed class ContentBuilder
{
    private readonly StringBuilder _sb = new();

    public byte[] ToBytes() => Encoding.Latin1.GetBytes(_sb.ToString());

    public ContentBuilder Op(string op)
    {
        _sb.Append(op).Append('\n');
        return this;
    }

    public void Save() => Op("q");

    public void Restore() => Op("Q");

    public void Transform(SKMatrix m) =>
        Op($"{Num(m.ScaleX)} {Num(m.SkewY)} {Num(m.SkewX)} {Num(m.ScaleY)} {Num(m.TransX)} {Num(m.TransY)} cm");

    public void Path(SKPath path)
    {
        using var it = path.CreateRawIterator();
        var pts = new SKPoint[4];
        var last = SKPoint.Empty;
        SKPathVerb verb;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Op($"{Num(pts[0].X)} {Num(pts[0].Y)} m");
                    last = pts[0];
                    break;
                case SKPathVerb.Line:
                    Op($"{Num(pts[1].X)} {Num(pts[1].Y)} l");
                    last = pts[1];
                    break;
                case SKPathVerb.Quad:
                    Quad(pts[0], pts[1], pts[2]);
                    last = pts[2];
                    break;
                case SKPathVerb.Conic:
                    // PDF has no conics (Skia uses them for exact circles): approximate with quadratics.
                    var quads = SKPath.ConvertConicToQuads(pts[0], pts[1], pts[2], it.ConicWeight(), 3);
                    for (var i = 0; i + 2 < quads.Length; i += 2)
                    {
                        Quad(quads[i], quads[i + 1], quads[i + 2]);
                    }

                    last = pts[2];
                    break;
                case SKPathVerb.Cubic:
                    Op($"{Num(pts[1].X)} {Num(pts[1].Y)} {Num(pts[2].X)} {Num(pts[2].Y)} {Num(pts[3].X)} {Num(pts[3].Y)} c");
                    last = pts[3];
                    break;
                case SKPathVerb.Close:
                    Op("h");
                    break;
            }
        }

        _ = last;
    }

    private void Quad(SKPoint p0, SKPoint q, SKPoint p2)
    {
        // Exact conversion of a quadratic Bézier to a cubic.
        var c1 = new SKPoint(p0.X + 2f / 3 * (q.X - p0.X), p0.Y + 2f / 3 * (q.Y - p0.Y));
        var c2 = new SKPoint(p2.X + 2f / 3 * (q.X - p2.X), p2.Y + 2f / 3 * (q.Y - p2.Y));
        Op($"{Num(c1.X)} {Num(c1.Y)} {Num(c2.X)} {Num(c2.Y)} {Num(p2.X)} {Num(p2.Y)} c");
    }

    public void Rect(SKRect r) => Op($"{Num(r.Left)} {Num(r.Top)} {Num(r.Width)} {Num(r.Height)} re");

    public void Fill(bool evenOdd = false) => Op(evenOdd ? "f*" : "f");

    public void Stroke() => Op("S");

    public void Clip() => Op("W n");

    public void LineWidth(float w) => Op($"{Num(w)} w");

    public void LineStyle(SKStrokeCap cap, SKStrokeJoin join) =>
        Op($"{(int)cap} J {join switch { SKStrokeJoin.Round => 1, SKStrokeJoin.Bevel => 2, _ => 0 }} j");

    public void DrawXObject(string resourceName, SKMatrix placement)
    {
        Save();
        Transform(placement);
        Op($"{resourceName} Do");
        Restore();
    }
}
