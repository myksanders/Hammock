using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Print.Imposition;

namespace Hammock.App.Drawing;

/// <summary>What preflight found (Phase 4, step 6).</summary>
internal enum PreflightKind
{
    /// <summary>A text frame's font isn't installed or in the project: a stand-in is drawn.</summary>
    FontMissing,

    /// <summary>A card's text doesn't fit its frame.</summary>
    Overset,

    /// <summary>A card's text names a symbol the project doesn't have.</summary>
    UnknownSymbol,

    /// <summary>A frame picture's file is gone: a placeholder prints.</summary>
    PictureMissing,

    /// <summary>A card's linked art can't be found or read: a placeholder prints.</summary>
    ArtMissing,

    /// <summary>A frame picture prints at fewer pixels per inch than the setup asks for.</summary>
    PictureLowResolution,

    /// <summary>A card's art prints at fewer pixels per inch than the setup asks for.</summary>
    ArtLowResolution,

    /// <summary>A text frame reaches outside the safe area, where the cut may take it.</summary>
    TextOutsideSafeArea,

    /// <summary>An art frame ends between the safe area and the trim: a stray cut shows its edge or a sliver of card.</summary>
    ArtEndsNearTrim,

    /// <summary>Pictures are RGB and will be converted with the profile: a note, not a problem.</summary>
    PicturesConverted,
}

/// <summary>
/// One line of preflight: what, where (the template, front or back, the layer, with its name, or the picture's file), the
/// first card it was found on (to show it), how many cards share it, and for resolution problems the resolution found.
/// </summary>
internal sealed record PreflightItem(PreflightKind Kind, Card? Card, TemplateId? Template, bool Back, LayerId? Layer, string Name)
{
    /// <summary>The front template the card is drawn with: the way to its back in the Design tab.</summary>
    public TemplateId? Front { get; init; }

    public int Cards { get; init; } = 1;

    public double Ppi { get; init; }

    /// <summary>A note to know about, not something wrong: export doesn't warn about it.</summary>
    public bool IsNote => Kind == PreflightKind.PicturesConverted;
}

/// <summary>
/// Checks what a print setup will print (step 6): fonts, text that doesn't fit, unknown symbols, missing pictures and
/// art, resolution against the setup's, text and art at the edges, and pictures converted to CMYK. Problems that come
/// from a template (a font, a picture, a frame's place) are listed once with the cards they affect; problems of one
/// card's own data are listed per card. Runs on the UI thread, yielding between cards so the window stays responsive.
/// </summary>
internal static class Preflight
{
    public static async Task<IReadOnlyList<PreflightItem>> RunAsync(ProjectViewModel project, PrintPages pages, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(pages);
        var current = project.Document.Current;
        var resolution = pages.Setup.PictureResolution;
        var shared = new Dictionary<(PreflightKind, TemplateId, bool, string), PreflightItem>();
        var own = new List<PreflightItem>();
        var inspected = new Dictionary<string, PictureInfo?>(StringComparer.Ordinal);
        var seen = new HashSet<CardId>();
        var anyPicture = false;

        TemplateId? front = null;
        void Shared(PreflightKind kind, Card card, TemplateId template, bool back, LayerId? layer, string name, double ppi = 0)
        {
            var key = (kind, template, back, layer?.ToString() ?? name);
            shared[key] = shared.TryGetValue(key, out var found)
                ? found with { Cards = found.Cards + 1, Ppi = Math.Min(found.Ppi, ppi) }
                : new PreflightItem(kind, card, template, back, layer, name) { Ppi = ppi, Front = front };
        }

        PictureInfo? Inspect(string? path)
        {
            if (path is null || !File.Exists(path))
            {
                return null;
            }

            if (!inspected.TryGetValue(path, out var info))
            {
                try
                {
                    info = PictureFiles.Inspect(path);
                }
                catch (UnreadablePictureException)
                {
                    info = null;
                }

                inspected[path] = info;
            }

            return info;
        }

        for (var index = 0; index < pages.CardCount; index++)
        {
            cancel.ThrowIfCancellationRequested();
            var card = pages.Card(index);
            if (!seen.Add(card.Id))
            {
                continue; // a copy: the same card, already checked
            }

            foreach (var side in new[] { SheetSide.Front, SheetSide.Back })
            {
                if (pages.Drawing(index, side) is not { } list || pages.Template(index, side) is not { } templateId
                    || current.FindTemplate(templateId) is not { } template)
                {
                    continue;
                }

                var back = side == SheetSide.Back;
                front = pages.Template(index, SheetSide.Front);
                void Own(PreflightItem item) => own.Add(item with { Front = front });
                string LayerName(LayerId? id) => id is { } l ? template.FindLayer(l)?.Name ?? "" : "";

                foreach (var frame in pages.FramesOf(list))
                {
                    var layer = frame.Frame.Text.Layer;
                    if (frame.Set.FontMissing)
                    {
                        Shared(PreflightKind.FontMissing, card, templateId, back, layer, LayerName(layer));
                    }

                    if (frame.Set.Overset)
                    {
                        Own(new PreflightItem(PreflightKind.Overset, card, templateId, back, layer, LayerName(layer)));
                    }

                    if (frame.Set.HasUnknownSymbols)
                    {
                        Own(new PreflightItem(PreflightKind.UnknownSymbol, card, templateId, back, layer, LayerName(layer)));
                    }

                    if (Outside(frame.Frame.Placement, frame.Frame.Text.Width, frame.Frame.Text.Height, list, template.SafeMargin))
                    {
                        Shared(PreflightKind.TextOutsideSafeArea, card, templateId, back, layer, LayerName(layer));
                    }
                }

                foreach (var placed in list.Pictures())
                {
                    anyPicture = true;
                    var asset = placed.Picture.Asset;
                    var layer = template.AllLayers().OfType<ImageLayer>().FirstOrDefault(l => l.Asset == asset)?.Id;
                    if (Inspect(project.Session.Assets.PathOf(asset)) is not { } info)
                    {
                        Shared(PreflightKind.PictureMissing, card, templateId, back, layer, asset);
                        continue;
                    }

                    var box = PicturePlacement.Place(info.PixelWidth, info.PixelHeight, info.PixelsPerInch, placed.Picture.Width.Points, placed.Picture.Height.Points, placed.Picture.Fit, default, 1);
                    var ppi = PicturePlacement.EffectivePpi(info.PixelWidth, box, Math.Sqrt(Math.Abs(placed.Placement.Determinant)));
                    if (ppi > 0 && ppi < resolution - 0.5)
                    {
                        Shared(PreflightKind.PictureLowResolution, card, templateId, back, layer, asset, ppi);
                    }
                }

                var location = project.LocateArt(card);
                foreach (var placed in list.Arts())
                {
                    var art = placed.Art;
                    var name = LayerName(art.Layer);
                    if (EndsNearTrim(placed.Placement, art.Width, art.Height, list, template.SafeMargin))
                    {
                        Shared(PreflightKind.ArtEndsNearTrim, card, templateId, back, art.Layer, name);
                    }

                    if (Inspect(location.Path) is not { } info)
                    {
                        if (location.HasLink)
                        {
                            Own(new PreflightItem(PreflightKind.ArtMissing, card, templateId, back, art.Layer, name));
                        }

                        continue;
                    }

                    anyPicture = true;
                    var box = PicturePlacement.Place(info.PixelWidth, info.PixelHeight, info.PixelsPerInch, art.Width.Points, art.Height.Points, art.Fit, art.Offset, art.Scale);
                    var ppi = PicturePlacement.EffectivePpi(info.PixelWidth, box, Math.Sqrt(Math.Abs(placed.Placement.Determinant)));
                    if (ppi > 0 && ppi < resolution - 0.5)
                    {
                        Own(new PreflightItem(PreflightKind.ArtLowResolution, card, templateId, back, art.Layer, name) { Ppi = ppi });
                    }
                }
            }

            await Task.Yield();
        }

        var items = new List<PreflightItem>(shared.Values);
        items.AddRange(own);
        if (anyPicture && pages.Setup.Profile is not null)
        {
            items.Add(new PreflightItem(PreflightKind.PicturesConverted, null, null, false, null, pages.Setup.Profile));
        }

        return [.. items.OrderBy(i => i.IsNote).ThenBy(i => i.Kind)];
    }

    // The safe area: the trim, less the safe margin on every side, in card points.
    private static RectD Safe(DisplayList list, Model.Units.Length margin) =>
        new(margin.Points, margin.Points, list.Size.Width.Points - (2 * margin.Points), list.Size.Height.Points - (2 * margin.Points));

    private static RectD Bounds(Affine placement, Model.Units.Length width, Model.Units.Length height)
    {
        var corners = new[] { new PointD(0, 0), new PointD(width.Points, 0), new PointD(0, height.Points), new PointD(width.Points, height.Points) }
            .Select(placement.Apply).ToList();
        var (left, top) = (corners.Min(p => p.X), corners.Min(p => p.Y));
        return new RectD(left, top, corners.Max(p => p.X) - left, corners.Max(p => p.Y) - top);
    }

    // A small allowance, so a frame drawn exactly on the safe line isn't reported.
    private const double Slack = 0.5;

    private static bool Outside(Affine placement, Model.Units.Length width, Model.Units.Length height, DisplayList list, Model.Units.Length margin)
    {
        var (b, safe) = (Bounds(placement, width, height), Safe(list, margin));
        return b.X < safe.X - Slack || b.Y < safe.Y - Slack || b.Right > safe.Right + Slack || b.Bottom > safe.Bottom + Slack;
    }

    // An edge of the frame lies past the safe line but short of the trim: neither safely inside nor bleeding off.
    private static bool EndsNearTrim(Affine placement, Model.Units.Length width, Model.Units.Length height, DisplayList list, Model.Units.Length margin)
    {
        var (b, safe) = (Bounds(placement, width, height), Safe(list, margin));
        var (w, h) = (list.Size.Width.Points, list.Size.Height.Points);
        static bool Between(double edge, double from, double to) => edge > Math.Min(from, to) + Slack && edge < Math.Max(from, to) - Slack;
        return Between(b.X, 0, safe.X) || Between(b.Y, 0, safe.Y) || Between(b.Right, safe.Right, w) || Between(b.Bottom, safe.Bottom, h);
    }
}
