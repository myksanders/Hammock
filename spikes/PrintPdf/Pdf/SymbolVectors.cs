using Hammock.Spikes.TextLayout.Render;
using ShimSkiaSharp;
using Svg.Skia;
using SK = SkiaSharp;

namespace Hammock.Spikes.PrintPdf.Pdf;

/// <summary>
/// SVG symbols as vector paths for the PDF. Walks Svg.Skia's drawing model (paths + paints) instead of a
/// flattened picture, so icons stay crisp vectors and their RGB colours go through colour management.
/// Unsupported SVG features (gradients, clipping, text, images) are reported, not silently rasterised.
/// </summary>
public sealed class SymbolVectors : IDisposable
{
    private readonly Dictionary<string, SKSvg> _svgs = new(StringComparer.Ordinal);

    public SymbolVectors(string folder)
    {
        foreach (var file in Directory.GetFiles(folder, "*.svg"))
        {
            var svg = new SKSvg();
            svg.Load(file);
            _svgs[Path.GetFileNameWithoutExtension(file)] = svg;
        }
    }

    public sealed record Shape(SK.SKPath Path, SK.SKMatrix Matrix, Ink? Fill, Ink? Stroke, float StrokeWidth, SK.SKStrokeCap Cap, SK.SKStrokeJoin Join);

    /// <summary>The symbol's shapes in its own coordinates, plus its bounds.</summary>
    public (IReadOnlyList<Shape> Shapes, SK.SKRect Bounds) Get(string id)
    {
        var svg = _svgs[id];
        var model = svg.Model ?? throw new InvalidOperationException($"Symbol {id} has no model");
        var shapes = new List<Shape>();
        var stack = new Stack<SK.SKMatrix>();
        var matrix = SK.SKMatrix.Identity;
        foreach (var command in model.Commands ?? [])
        {
            switch (command)
            {
                case SaveCanvasCommand:
                    stack.Push(matrix);
                    break;
                case RestoreCanvasCommand:
                    matrix = stack.Count > 0 ? stack.Pop() : SK.SKMatrix.Identity;
                    break;
                case SetMatrixCanvasCommand set:
                    matrix = svg.SkiaModel.ToSKMatrix(set.TotalMatrix);
                    break;
                case DrawPathCanvasCommand draw when draw.Path is not null && draw.Paint is not null:
                {
                    var paint = draw.Paint;
                    if (paint.Shader is not null)
                    {
                        throw new NotSupportedException($"Symbol {id}: gradients/patterns are not supported yet");
                    }

                    var color = paint.Color is { } c ? new RgbInk(c.Red, c.Green, c.Blue) : null;
                    var path = svg.SkiaModel.ToSKPath(draw.Path);
                    var fill = paint.Style is SKPaintStyle.Fill or SKPaintStyle.StrokeAndFill ? color : null;
                    var stroke = paint.Style is SKPaintStyle.Stroke or SKPaintStyle.StrokeAndFill ? color : null;
                    shapes.Add(new Shape(path, matrix, fill, stroke, paint.StrokeWidth,
                        svg.SkiaModel.ToSKStrokeCap(paint.StrokeCap), svg.SkiaModel.ToSKStrokeJoin(paint.StrokeJoin)));
                    break;
                }

                default:
                    throw new NotSupportedException($"Symbol {id}: SVG feature {command.GetType().Name} is not supported yet");
            }
        }

        return (shapes, svg.SkiaModel.ToSKRect(model.CullRect));
    }

    public void Dispose()
    {
        foreach (var svg in _svgs.Values)
        {
            svg.Dispose();
        }
    }
}
