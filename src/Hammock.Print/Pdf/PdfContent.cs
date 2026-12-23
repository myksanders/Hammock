using System.Text;
using Hammock.Evaluation;
using SkiaSharp;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print.Pdf;

/// <summary>
/// Writes one content stream's page-description operators, keeping the current transformation (from the stream's
/// own space), which patterns and transparency groups need.
/// </summary>
internal sealed class PdfContent
{
    private readonly StringBuilder _sb = new();
    private readonly Stack<Affine> _saved = new();

    /// <summary>Maps the current user space to this stream's own space.</summary>
    public Affine Current { get; private set; } = Affine.Identity;

    public byte[] ToBytes() => Encoding.Latin1.GetBytes(_sb.ToString());

    public void Op(string op) => _sb.Append(op).Append('\n');

    public void Save()
    {
        _saved.Push(Current);
        Op("q");
    }

    public void Restore()
    {
        Current = _saved.Pop();
        Op("Q");
    }

    /// <summary>Concatenates <paramref name="m"/>: points it maps are in the user space from before.</summary>
    public void Concat(Affine m)
    {
        if (m == Affine.Identity)
        {
            return;
        }

        Current = m.Then(Current);
        Op($"{Num(m.M11)} {Num(m.M12)} {Num(m.M21)} {Num(m.M22)} {Num(m.Dx)} {Num(m.Dy)} cm");
    }

    public void Path(SKPath path)
    {
        using var it = path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Op($"{Num(pts[0].X)} {Num(pts[0].Y)} m");
                    break;
                case SKPathVerb.Line:
                    Op($"{Num(pts[1].X)} {Num(pts[1].Y)} l");
                    break;
                case SKPathVerb.Quad:
                    Quad(pts[0], pts[1], pts[2]);
                    break;
                case SKPathVerb.Conic:
                    // PDF has no conics (Skia makes round corners and ellipses of them): close quadratics stand in.
                    var quads = SKPath.ConvertConicToQuads(pts[0], pts[1], pts[2], it.ConicWeight(), 3);
                    for (var i = 0; i + 2 < quads.Length; i += 2)
                    {
                        Quad(quads[i], quads[i + 1], quads[i + 2]);
                    }

                    break;
                case SKPathVerb.Cubic:
                    Op($"{Num(pts[1].X)} {Num(pts[1].Y)} {Num(pts[2].X)} {Num(pts[2].Y)} {Num(pts[3].X)} {Num(pts[3].Y)} c");
                    break;
                case SKPathVerb.Close:
                    Op("h");
                    break;
            }
        }
    }

    // A quadratic Bézier as the cubic that draws exactly the same curve.
    private void Quad(SKPoint p0, SKPoint q, SKPoint p2)
    {
        double c1x = p0.X + (2.0 / 3 * (q.X - p0.X)), c1y = p0.Y + (2.0 / 3 * (q.Y - p0.Y));
        double c2x = p2.X + (2.0 / 3 * (q.X - p2.X)), c2y = p2.Y + (2.0 / 3 * (q.Y - p2.Y));
        Op($"{Num(c1x)} {Num(c1y)} {Num(c2x)} {Num(c2y)} {Num(p2.X)} {Num(p2.Y)} c");
    }

    public void Rect(double x, double y, double width, double height) => Op($"{Num(x)} {Num(y)} {Num(width)} {Num(height)} re");

    public void Fill(bool evenOdd) => Op(evenOdd ? "f*" : "f");

    public void Stroke() => Op("S");

    public void Clip(bool evenOdd) => Op(evenOdd ? "W* n" : "W n");

    public void Do(string name) => Op($"{name} Do");

    public void State(string name) => Op($"{name} gs");
}
