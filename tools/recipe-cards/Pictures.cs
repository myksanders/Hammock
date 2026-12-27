using Hammock.App.Drawing;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Services.Projects;
using SkiaSharp;

namespace Hammock.RecipeCards;

/// <summary>Pictures of the cards, to look at while designing them and to show the deck: each card, and all of them side by side.</summary>
internal static class Pictures
{
    /// <param name="only">The effects whose cards are wanted, or none for all.</param>
    /// <param name="ink">Whether to draw the ink alone, as it prints at home, rather than foil and height as on screen.</param>
    public static async Task WriteAsync(string project, string folder, double dpi, IReadOnlyCollection<string> only, bool ink = false)
    {
        var session = ProjectSession.Open(project);
        await using var open = new ProjectViewModel(session, null!, message => throw new InvalidOperationException(message));
        var names = only.Select(NodeText.Recipe).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var title = session.Document.Current.Schema.Fields[0].Id;
        var cards = session.Document.Current.Cards.Values.Where(c => names.Count == 0 || names.Contains(((TextValue)c.Get(title)!).Text)).ToList();
        var files = cards.Select(c => $"{((TextValue)c.Get(title)!).Text.ToLowerInvariant().Replace(' ', '-')}{(c.Get(Deck.Number) is NumberValue n ? $"-{n.Number}" : "")}.png").ToList();
        var result = await SetExporter.ExportAsync(open, cards, files, new ExportOptions(folder, dpi, WithBleed: false, Backs: true) { ShowsFinishes = !ink });
        if (result.FontsMissing.Count > 0)
        {
            throw new InvalidOperationException("A font is missing.");
        }

        Sheet(folder, "fronts.png", files, dpi);
        Sheet(folder, "backs.png", [.. files.Select(SetExporter.BackName)], dpi);
    }

    /// <summary>The deck as the PDF its first print setup makes.</summary>
    public static async Task PdfAsync(string project, string folder)
    {
        await using var open = new ProjectViewModel(ProjectSession.Open(project), null!, message => throw new InvalidOperationException(message));
        Directory.CreateDirectory(folder);
        await PdfExporter.ExportAsync(open, open.Document.Current.PrintSetups[0], Path.Combine(folder, "recipe-cards.pdf"));
    }

    private static void Sheet(string folder, string name, List<string> files, double dpi)
    {
        var columns = files.Count <= 9 ? Math.Min(files.Count, 3) : files.Count % 5 == 0 ? 5 : files.Count % 7 == 0 ? 7 : 6;
        var gap = (int)(dpi * 4 / 25.4);
        var pictures = files.Select(f => SKBitmap.Decode(Path.Combine(folder, f))).ToList();
        var (width, height) = (pictures[0].Width, pictures[0].Height);
        var rows = (files.Count + columns - 1) / columns;
        using var sheet = new SKBitmap((columns * (width + gap)) + gap, (rows * (height + gap)) + gap);
        using var canvas = new SKCanvas(sheet);
        canvas.Clear(new SKColor(0xD8, 0xD4, 0xCA));
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < pictures.Count; i++)
        {
            var (x, y) = (gap + (i % columns * (width + gap)), gap + (i / columns * (height + gap)));
            using var corner = new SKRoundRect(new SKRect(x, y, x + width, y + height), (float)(dpi * 3 / 25.4));
            canvas.Save();
            canvas.ClipRoundRect(corner, antialias: true);
            canvas.DrawBitmap(pictures[i], x, y, paint);
            canvas.Restore();
            pictures[i].Dispose();
        }

        using var file = File.Create(Path.Combine(folder, name));
        sheet.Encode(file, SKEncodedImageFormat.Png, 100);
    }
}
