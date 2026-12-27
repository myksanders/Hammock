using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Points made to differ (<see cref="VariedPoints"/>).</summary>
internal static class VariedPlaces
{
    // A picture that steers points is always drawn this sharp and in its own colours, whatever the canvas, a proof or print asks for: the
    // points must be the same everywhere.
    private const double PixelsPerPoint = 100 / 72.0;
    private const double MostPixels = 1_500_000;

    public static IReadOnlyList<LookPlace> Of(VariedPoints v, IReadOnlyList<LookPlace> places, LookGeometry geometry)
    {
        if (places.Count == 0)
        {
            return places;
        }

        var brightness = v is { How: LookVary.ByBrightness, By: { } by } ? Brightness(by, places, geometry) : null;
        return [.. places.Select((p, i) =>
        {
            double Part(int which) => v.How switch
            {
                LookVary.ByChance => Seeds.Part(v.Seed, i, Seeds.Varied + which),
                LookVary.InOrder => places.Count < 2 ? 0 : i / (places.Count - 1.0),
                _ => brightness?[i] ?? 0,
            };
            var way = (v.How == LookVary.ByChance ? 360 * Seeds.Part(v.Seed, i, Seeds.Varied + 3) : p.Turn) * Math.PI / 180;
            var move = v.Move.At(Part(2));
            return new LookPlace(p.X - (Math.Sin(way) * move), p.Y - (Math.Cos(way) * move), p.Turn + v.Turn.At(Part(1)), p.Size * Math.Max(0, v.Size.At(Part(0))));
        })];
    }

    // How light the picture is at each place, from 0 for black or nothing to 1.
    private static double[] Brightness(Effect by, IReadOnlyList<LookPlace> places, LookGeometry geometry)
    {
        var (left, top, right, bottom) = (places.Min(p => p.X) - 1, places.Min(p => p.Y) - 1, places.Max(p => p.X) + 1, places.Max(p => p.Y) + 1);
        var area = RectD.FromCorners(left, top, right, bottom);
        var scale = Math.Min(PixelsPerPoint, Math.Sqrt(MostPixels / (area.Width * area.Height)));
        using var image = EffectRaster.Render(by, geometry.Layer, area, scale, new Plain(geometry.Sources));
        using var pixels = SKBitmap.FromImage(image);
        return [.. places.Select(p =>
        {
            var x = Math.Clamp((int)((p.X - left) / area.Width * pixels.Width), 0, pixels.Width - 1);
            var y = Math.Clamp((int)((p.Y - top) / area.Height * pixels.Height), 0, pixels.Height - 1);
            var c = pixels.GetPixel(x, y);
            return ((0.2126 * c.Red) + (0.7152 * c.Green) + (0.0722 * c.Blue)) / 255 * (c.Alpha / 255.0);
        })];
    }

    // The same text and pictures, without what is special about one way of showing them.
    private sealed class Plain(IRenderSources from) : IRenderSources
    {
        private readonly IRenderSources _from = from.InkProof?.Plain ?? from;

        public LaidOutText? Text(TextOp text) => _from.Text(text);

        public SourceImage? Asset(string asset) => _from.Asset(asset);

        public SourceImage? Art(CardId card) => _from.Art(card);
    }
}
