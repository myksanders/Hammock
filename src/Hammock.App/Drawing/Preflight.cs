using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Print;
using Hammock.Print.Imposition;
using Hammock.Rendering;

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

    /// <summary>
    /// A look's soft part is too big to draw at the setup's resolution (more than <see cref="EffectPictures.MaxPrintPixels"/>)
    /// and prints at a lower one.
    /// </summary>
    LookLowResolution,

    /// <summary>An outline is thinner than a press can be trusted to hold (<see cref="Preflight.ThinnestLine"/>).</summary>
    OutlineTooThin,

    /// <summary>A colour takes more ink than the setup's shop allows (ADR 0058).</summary>
    TooMuchInk,

    /// <summary>Pictures are RGB and will be converted with the profile: a note, not a problem.</summary>
    PicturesConverted,

    /// <summary>A look takes long to draw for print, counting every card it differs on: a note, not a problem.</summary>
    LookSlow,

    /// <summary>Layers blend, and will mix ink by ink with the profile: a note, not a problem (ADR 0051).</summary>
    BlendsInInk,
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

    /// <summary>For too much ink, the most found, all four inks added up in percent.</summary>
    public double Ink { get; init; }

    /// <summary>For a slow look, about how long drawing it for every card it differs on takes.</summary>
    public TimeSpan Time { get; init; }

    /// <summary>A note to know about, not something wrong: export doesn't warn about it.</summary>
    public bool IsNote => Kind is PreflightKind.PicturesConverted or PreflightKind.LookSlow or PreflightKind.BlendsInInk;
}

/// <summary>
/// Checks what a print setup will print (step 6): fonts, text that doesn't fit, unknown symbols, missing pictures and
/// art, resolution against the setup's, text and art at the edges, and pictures converted to CMYK. Problems that come
/// from a template (a font, a picture, a frame's place) are listed once with the cards they affect; problems of one
/// card's own data are listed per card. Runs on the UI thread, yielding between cards so the window stays responsive.
/// Looks (Phase 5, step 6): soft parts too big to draw at the setup's resolution, and looks slow to draw for print,
/// timed on the first card they're on, off the UI thread, and counted for each card they differ on.
/// </summary>
internal static class Preflight
{
    /// <summary>A look that takes longer than this to draw for the whole job is noted.</summary>
    public static readonly TimeSpan SlowLook = TimeSpan.FromSeconds(20);

    /// <summary>The thinnest line that prints reliably: a quarter of a point, as printers ask for.</summary>
    public static readonly Length ThinnestLine = Length.Point(0.25m);

    public static async Task<IReadOnlyList<PreflightItem>> RunAsync(ProjectViewModel project, PrintPages pages, TimeProvider? time = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(pages);
        time ??= TimeProvider.System;
        var looks = new Dictionary<(TemplateId, bool, LayerId?), LookCount>();
        var current = project.Document.Current;
        var resolution = pages.Setup.PictureResolution;
        var shared = new Dictionary<(PreflightKind, TemplateId, bool, string), PreflightItem>();
        var own = new List<PreflightItem>();
        var inspected = new Dictionary<string, PictureInfo?>(StringComparer.Ordinal);
        var seen = new HashSet<CardId>();
        var anyPicture = false;
        var blending = new HashSet<LayerId>();

        // Ink adds up only in CMYK, so without a profile there is nothing to check.
        using var profile = pages.Setup is { Profile: { } named, InkLimit: not null } ? project.Session.Profiles.Load(named) : null;
        var inks = profile is null ? null : new InkUse(profile);
        var inkLimit = pages.Setup.InkLimit ?? double.MaxValue;

        TemplateId? front = null;
        void Shared(PreflightKind kind, Card card, TemplateId template, bool back, LayerId? layer, string name, double ppi = 0)
        {
            var key = (kind, template, back, layer?.ToString() ?? name);
            shared[key] = shared.TryGetValue(key, out var found)
                ? found with { Cards = found.Cards + 1, Ppi = Math.Min(found.Ppi, ppi) }
                : new PreflightItem(kind, card, template, back, layer, name) { Ppi = ppi, Front = front };
        }

        void Inked(double ink, Card card, TemplateId template, bool back, LayerId? layer, string name)
        {
            if (ink <= inkLimit + 0.5)
            {
                return;
            }

            Shared(PreflightKind.TooMuchInk, card, template, back, layer, name);
            var key = (PreflightKind.TooMuchInk, template, back, layer?.ToString() ?? name);
            shared[key] = shared[key] with { Ink = Math.Max(shared[key].Ink, ink) };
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

                async Task CheckLooksAsync(DisplayList drawn, bool onBack, TemplateId from, Func<LayerId?, string> named, Card on)
                {
                    var placedLooks = drawn.Looks();
                    if (placedLooks.Count == 0)
                    {
                        return;
                    }

                    var sources = project.Prepare(drawn);
                    foreach (var (look, placement) in placedLooks)
                    {
                        var parts = SoftParts(look, placement, sources, resolution).ToList();
                        if (parts.Count == 0)
                        {
                            continue;
                        }

                        var scale = Math.Sqrt(Math.Abs(placement.Determinant));
                        foreach (var low in parts.Where(p => p.Got < p.Wanted * 0.999))
                        {
                            Shared(PreflightKind.LookLowResolution, on, from, onBack, look.Layer, named(look.Layer), low.Got * 72 / (scale > 0 ? scale : 1));
                        }

                        var key = (from, onBack, look.Layer);
                        if (!looks.TryGetValue(key, out var count))
                        {
                            var start = time.GetTimestamp();
                            await Task.Run(() => DrawForPrint(look, parts, sources), cancel);
                            count = looks[key] = new LookCount(new PreflightItem(PreflightKind.LookSlow, on, from, onBack, look.Layer, named(look.Layer)) { Front = front }, time.GetElapsedTime(start));
                        }

                        count.Differ.Add((look.Effect, look.Children, scale));
                    }
                }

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

                    if (inks is not null)
                    {
                        Inked(inks.Of(frame.Set, frame.Frame.Text.Stroke), card, templateId, back, layer, LayerName(layer));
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
                    var layer = placed.Look ?? template.AllLayers().OfType<ImageLayer>().FirstOrDefault(l => l.Asset == asset)?.Id;
                    if (Inspect(project.Session.Assets.PathOf(asset)) is not { } info)
                    {
                        Shared(PreflightKind.PictureMissing, card, templateId, back, layer, asset);
                        continue;
                    }

                    if (placed.Picture.Scaling == PictureScaling.Pixels)
                    {
                        continue; // big pixels are the point
                    }

                    var box = PicturePlacement.Place(info.PixelWidth, info.PixelHeight, info.PixelsPerInch, placed.Picture.Width.Points, placed.Picture.Height.Points, placed.Picture.Fit, default, 1);
                    var ppi = PicturePlacement.EffectivePpi(info.PixelWidth, box, Math.Sqrt(Math.Abs(placed.Placement.Determinant)));
                    if (ppi > 0 && ppi < resolution - 0.5)
                    {
                        Shared(PreflightKind.PictureLowResolution, card, templateId, back, layer, asset, ppi);
                    }
                }

                await CheckLooksAsync(list, back, templateId, LayerName, card);

                foreach (var (look, _) in inks is null ? [] : list.Looks())
                {
                    Inked(inks!.Of(look.Effect) * look.Opacity, card, templateId, back, look.Layer, LayerName(look.Layer));
                }

                foreach (var (drawn, scale, opacity) in Drawn(CardEvaluator.Adapt(template, card, current.Swatches).Layers, 1, 1))
                {
                    if (inks is not null && drawn is ShapeLayer shape)
                    {
                        var resolved = (ShapeLayer)TemplateColours.Map(shape, current.Resolve);
                        Inked(Math.Max(inks.Of(resolved.Fill), inks.Of(resolved.Stroke)) * opacity, card, templateId, back, drawn.Id, LayerName(drawn.Id));
                    }

                    if (LayerOutline.Of(drawn) is { } line && line.Width > Length.Zero && line.Width.Points * scale < ThinnestLine.Points * 0.999)
                    {
                        Shared(PreflightKind.OutlineTooThin, card, templateId, back, drawn.Id, LayerName(drawn.Id));
                    }

                    if (drawn.Blend != LayerBlend.Normal)
                    {
                        blending.Add(drawn.Id);
                    }
                }

                var location = project.LocateArt(card);
                foreach (var placed in list.Arts())
                {
                    var art = placed.Art;
                    var name = LayerName(art.Layer);
                    if (!placed.InLook && EndsNearTrim(placed.Placement, art.Width, art.Height, list, template.SafeMargin))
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
                    if (art.Scaling == PictureScaling.Pixels)
                    {
                        continue;
                    }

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
        foreach (var count in looks.Values.Where(c => c.Each * c.Differ.Count >= SlowLook))
        {
            items.Add(count.First with { Cards = count.Differ.Count, Time = count.Each * count.Differ.Count });
        }
        if (anyPicture && pages.Setup.Profile is not null)
        {
            items.Add(new PreflightItem(PreflightKind.PicturesConverted, null, null, false, null, pages.Setup.Profile));
        }

        if (blending.Count > 0 && pages.Setup.Profile is { } mixing)
        {
            items.Add(new PreflightItem(PreflightKind.BlendsInInk, null, null, false, null, mixing) { Cards = blending.Count });
        }

        return [.. items.OrderBy(i => i.IsNote).ThenBy(i => i.Kind)];
    }

    // The layers that will be drawn, in groups too, each with how much its place on the card scales it and how opaque it is.
    private static IEnumerable<(Layer Layer, double Scale, double Opacity)> Drawn(IEnumerable<Layer> layers, double scale, double opacity)
    {
        foreach (var layer in layers.Where(l => l.Visible && l.Opacity > 0))
        {
            var own = scale * Math.Sqrt(Math.Abs(layer.Transform.ScaleX * layer.Transform.ScaleY));
            yield return (layer, own, opacity * layer.Opacity);
            foreach (var inner in layer is GroupLayer group ? Drawn(group.Layers, own, opacity * layer.Opacity) : [])
            {
                yield return inner;
            }
        }
    }

    // Each soft part of a look, the area it prints and the resolution it prints at there (as CardPainter does).
    private static IEnumerable<(Effect Part, RectD Area, double Wanted, double Got)> SoftParts(EffectOp look, Affine placement, IRenderSources sources, int resolution)
    {
        var scale = Math.Sqrt(Math.Abs(placement.Determinant));
        var wanted = resolution / 72.0 * (scale > 0 ? scale : 1);
        var parts = EffectParts.Of(look.Effect);
        foreach (var part in parts.Under.Concat(parts.Over).Where(p => !EffectParts.IsShapes(p)))
        {
            if (EffectPictures.Area(part, look.Children, sources) is { } area)
            {
                yield return (part, area, wanted, EffectPictures.PrintPixelsPerPoint(area, wanted));
            }
        }
    }

    // Draws a look's soft parts as print would, for timing: the pictures are thrown away.
    private static void DrawForPrint(EffectOp look, IEnumerable<(Effect Part, RectD Area, double Wanted, double Got)> parts, IRenderSources sources)
    {
        foreach (var (part, area, _, got) in parts)
        {
            if (part is FillEffect fill)
            {
                _ = EffectPictures.Coverage(fill.Picture, look.Children, area, got, sources);
            }
            else
            {
                using var picture = EffectPictures.Render(part, look.Children, area, got, sources);
            }
        }
    }

    // A look on one template layer: the first card it's on, how long that took to draw, and what it draws on each card.
    private sealed class LookCount(PreflightItem first, TimeSpan each)
    {
        public PreflightItem First { get; } = first;

        public TimeSpan Each { get; } = each;

        // Each different drawing of the look: print draws it once for each (ADR 0049).
        public HashSet<(Effect, Model.ValueList<DrawOp>, double)> Differ { get; } = [];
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
