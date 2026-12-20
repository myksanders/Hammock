using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Graphics.Svg;

/// <summary>Things in an SVG file that a Hammock template can't hold, and so were left out or simplified.</summary>
public enum SvgLeftOut
{
    /// <summary>Text, which would need the file's fonts: convert it to outlines before saving the SVG.</summary>
    Text,

    /// <summary>Pictures embedded in or linked from the SVG.</summary>
    Picture,

    /// <summary>Opacity masks: the shapes are brought in unmasked.</summary>
    Mask,

    /// <summary>Filters and effects such as blurs and shadows: the shapes are brought in without them.</summary>
    Effect,

    /// <summary>Pattern fills: the shapes are brought in without them.</summary>
    Pattern,
}

/// <summary>
/// What an SVG file became: a group of editable layers measured from the file's top-left corner, the size of the
/// file's page, and what had to be left out (with how often).
/// </summary>
public sealed record SvgImportResult(GroupLayer Group, Length Width, Length Height, IReadOnlyDictionary<SvgLeftOut, int> LeftOut);

/// <summary>A file that isn't an SVG drawing Hammock can read.</summary>
public sealed class SvgImportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Turns an SVG file into Hammock layers that can be edited like ones drawn in Hammock: groups stay groups (named
/// as in Illustrator's or Inkscape's layers panel), rectangles and ellipses stay rectangles and ellipses where they
/// can, and everything else becomes paths. Fills, outlines, gradients, opacity and clipping masks come across; see
/// <see cref="SvgLeftOut"/> for what doesn't. ADR 0022 says why Hammock reads SVG itself.
/// </summary>
/// <remarks>
/// A user unit is a CSS pixel (1/96 inch), except in files from Adobe Illustrator, where it is a point: Illustrator
/// writes its points as pixels, and a designer expects the size they drew.
/// </remarks>
public static partial class SvgImport
{
    internal static readonly XNamespace SvgNamespace = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";
    private static readonly XNamespace Inkscape = "http://www.inkscape.org/namespaces/inkscape";

    /// <summary>Reads the drawing in <paramref name="svg"/> into a group named <paramref name="name"/>.</summary>
    /// <exception cref="SvgImportException">The file isn't XML, or isn't an SVG drawing.</exception>
    public static SvgImportResult Read(Stream svg, string name, LayerNames names)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentNullException.ThrowIfNull(names);
        var document = Load(svg);
        var root = document.Root!;
        if (root.Name.LocalName != "svg" || (root.Name.Namespace != SvgNamespace && root.Name.Namespace != XNamespace.None))
        {
            throw new SvgImportException("The file isn't an SVG drawing.");
        }

        return new Importer(document, names).Run(name);
    }

    private static XDocument Load(Stream svg)
    {
        // Older Illustrator files declare their namespaces as entities, so the DTD is read, but nothing is
        // fetched from outside the file and entities can't grow without bound.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = 1_000_000,
        };
        try
        {
            using var reader = XmlReader.Create(svg, settings);
            return XDocument.Load(reader);
        }
        catch (XmlException e)
        {
            throw new SvgImportException(e.Message, e);
        }
    }

    [GeneratedRegex(@"_x([0-9A-Fa-f]{2,4})_|_")]
    private static partial Regex IllustratorEscape();

    [GeneratedRegex(@"_\d+_$")]
    private static partial Regex IllustratorDuplicate();

    /// <summary>A rectangle in user units, used for gradients and masks measured against a shape's bounds.</summary>
    private readonly record struct Box(double X, double Y, double Width, double Height)
    {
        public static Box Around(IEnumerable<PointD> points)
        {
            var r = RectD.Around(points);
            return new Box(r.X, r.Y, r.Width, r.Height);
        }

        /// <summary>Maps the unit square onto this box.</summary>
        public Affine UnitSquare => new(Width, 0, 0, Height, X, Y);
    }

    /// <summary>A shape's outline in its user units, and its paint layer's own placement on the card.</summary>
    private sealed record Outline(List<RawFigure> Figures, Box Bounds);

    private sealed class Importer
    {
        private const int MaxDepth = 64;
        private readonly XDocument _document;
        private readonly LayerNames _names;
        private readonly Dictionary<string, XElement> _ids = new(StringComparer.Ordinal);
        private readonly SvgStyleSheet _sheet;
        private readonly bool _illustrator;
        private readonly Dictionary<SvgLeftOut, int> _leftOut = [];
        private readonly HashSet<XElement> _following = [];
        private (double Width, double Height) _viewport;

        public Importer(XDocument document, LayerNames names)
        {
            (_document, _names) = (document, names);
            foreach (var element in document.Descendants())
            {
                if ((string?)element.Attribute("id") is { Length: > 0 } id)
                {
                    _ids.TryAdd(id, element);
                }
            }

            _sheet = new SvgStyleSheet(document.Descendants().Where(e => IsSvg(e, "style")).Select(e => e.Value));
            _illustrator = document.Nodes().Concat(document.Root!.Nodes()).OfType<XComment>()
                .Any(c => c.Value.Contains("Generator: Adobe Illustrator", StringComparison.OrdinalIgnoreCase));
        }

        public SvgImportResult Run(string name)
        {
            var root = _document.Root!;
            var userUnit = _illustrator ? 1.0 : 0.75; // points per user unit
            var viewBox = SvgLengths.Numbers((string?)root.Attribute("viewBox")) is [var vx, var vy, var vw, var vh] && vw > 0 && vh > 0
                ? new Box(vx, vy, vw, vh)
                : (Box?)null;

            var width = PageSide((string?)root.Attribute("width"), viewBox?.Width, userUnit, 300);
            var height = PageSide((string?)root.Attribute("height"), viewBox?.Height, userUnit, 150);
            var page = viewBox is { } box
                ? ViewBoxTransform(box, width, height, (string?)root.Attribute("preserveAspectRatio"))
                : Affine.Scale(userUnit, userUnit);
            _viewport = viewBox is { } b ? (b.Width, b.Height) : (width / userUnit, height / userUnit);

            var declared = _sheet.Declarations(root);
            var style = SvgStyle.Initial.With(declared, Diagonal());
            var ctm = SvgTransforms.Parse((string?)root.Attribute("transform")).Then(page);
            var layers = Children(root, ctm, style, depth: 0);
            var group = new GroupLayer(LayerId.New(), name, Transform.Identity, SvgOwnProperties.Opacity(declared), true, false, [.. layers]);
            return new SvgImportResult(group, Points(width), Points(height), _leftOut);
        }

        /// <summary>The page's width or height in points, from its own attribute or else its view box.</summary>
        private static double PageSide(string? attribute, double? viewBoxSide, double userUnit, double fallback)
        {
            var unit = SvgLengths.Unit(attribute);
            if (unit != "%" && SvgLengths.Parse(attribute) is { } length and > 0)
            {
                // Plain numbers and pixels are user units; real units (mm, in…) are what they say.
                return unit is "" or "px" ? length * userUnit : length * 0.75;
            }

            return (viewBoxSide ?? fallback) * userUnit;
        }

        /// <summary>Maps a view box onto a viewport, as <c>preserveAspectRatio</c> says (centred and fitted unless told otherwise).</summary>
        private static Affine ViewBoxTransform(Box box, double width, double height, string? aspect)
        {
            var parts = (aspect ?? "xMidYMid meet").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var align = parts.FirstOrDefault(p => p != "defer") ?? "xMidYMid";
            var (sx, sy) = (width / box.Width, height / box.Height);
            if (align != "none")
            {
                var s = parts.Contains("slice") ? Math.Max(sx, sy) : Math.Min(sx, sy);
                (sx, sy) = (s, s);
            }

            var spareX = width - (box.Width * sx);
            var spareY = height - (box.Height * sy);
            var dx = align.Contains("xMid", StringComparison.Ordinal) ? spareX / 2 : align.Contains("xMax", StringComparison.Ordinal) ? spareX : 0;
            var dy = align.Contains("YMid", StringComparison.Ordinal) ? spareY / 2 : align.Contains("YMax", StringComparison.Ordinal) ? spareY : 0;
            return Affine.Translation(-box.X, -box.Y).Then(Affine.Scale(sx, sy)).Then(Affine.Translation(dx, dy));
        }

        private double Diagonal() => Math.Sqrt(((_viewport.Width * _viewport.Width) + (_viewport.Height * _viewport.Height)) / 2);

        private List<Layer> Children(XElement parent, Affine ctm, SvgStyle style, int depth) =>
            [.. parent.Elements().Select(e => Element(e, ctm, style, depth + 1)).OfType<Layer>()];

        /// <summary>The layer an element becomes, or null when it draws nothing.</summary>
        private Layer? Element(XElement element, Affine parentCtm, SvgStyle parentStyle, int depth)
        {
            if (depth > MaxDepth || (element.Name.Namespace != SvgNamespace && element.Name.Namespace != XNamespace.None))
            {
                return null;
            }

            var kind = element.Name.LocalName;
            if (kind is "text" or "image" or "foreignObject")
            {
                Count(kind == "text" ? SvgLeftOut.Text : SvgLeftOut.Picture);
                return null;
            }

            if (kind is not ("g" or "a" or "svg" or "switch" or "use" or "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon"))
            {
                return null; // definitions, metadata and the like draw nothing themselves
            }

            var declared = _sheet.Declarations(element);
            var style = parentStyle.With(declared, Diagonal());
            var ctm = SvgTransforms.Parse((string?)element.Attribute("transform")).Then(parentCtm);
            var layer = kind switch
            {
                "g" or "a" => Group(element, Children(element, ctm, style, depth)),
                "switch" => element.Elements().Select(e => Element(e, ctm, style, depth + 1)).FirstOrDefault(l => l is not null),
                "svg" => NestedSvg(element, ctm, style, depth),
                "use" => Use(element, ctm, style, depth),
                _ => Shape(element, kind, ctm, style),
            };
            if (layer is null)
            {
                return null;
            }

            if (declared.ContainsKey("filter"))
            {
                Count(SvgLeftOut.Effect);
            }

            if (declared.ContainsKey("mask"))
            {
                Count(SvgLeftOut.Mask);
            }

            layer = layer with
            {
                Opacity = layer.Opacity * SvgOwnProperties.Opacity(declared),
                Visible = layer.Visible && SvgOwnProperties.Displayed(declared),
            };

            return SvgOwnProperties.Reference(declared, "clip-path") is { } clipId && _ids.GetValueOrDefault(clipId) is { } clip && IsSvg(clip, "clipPath")
                ? Clipped(layer, clip, element, ctm, style)
                : layer;
        }

        private GroupLayer? Group(XElement element, List<Layer> layers) =>
            layers.Count == 0 ? null : new GroupLayer(LayerId.New(), NameOf(element, _names.Group), Transform.Identity, 1, true, false, [.. layers]);

        private GroupLayer? NestedSvg(XElement element, Affine ctm, SvgStyle style, int depth)
        {
            var x = SvgLengths.Parse((string?)element.Attribute("x"), _viewport.Width) ?? 0;
            var y = SvgLengths.Parse((string?)element.Attribute("y"), _viewport.Height) ?? 0;
            var width = SvgLengths.Parse((string?)element.Attribute("width"), _viewport.Width) ?? _viewport.Width;
            var height = SvgLengths.Parse((string?)element.Attribute("height"), _viewport.Height) ?? _viewport.Height;
            var inner = Affine.Translation(x, y);
            if (SvgLengths.Numbers((string?)element.Attribute("viewBox")) is [var vx, var vy, var vw, var vh] && vw > 0 && vh > 0)
            {
                inner = ViewBoxTransform(new Box(vx, vy, vw, vh), width, height, (string?)element.Attribute("preserveAspectRatio")).Then(inner);
            }

            return Group(element, Children(element, inner.Then(ctm), style, depth));
        }

        /// <summary>A copy of another element (Illustrator's symbols), moved by the use's x and y.</summary>
        private Layer? Use(XElement element, Affine ctm, SvgStyle style, int depth)
        {
            var target = SvgReferences.Id((string?)element.Attribute(XLink + "href") ?? (string?)element.Attribute("href"));
            if (target is null || !_ids.TryGetValue(target, out var referenced) || !_following.Add(referenced))
            {
                return null; // missing, or a use that would copy itself forever
            }

            try
            {
                var x = SvgLengths.Parse((string?)element.Attribute("x"), _viewport.Width) ?? 0;
                var y = SvgLengths.Parse((string?)element.Attribute("y"), _viewport.Height) ?? 0;
                var placed = Affine.Translation(x, y).Then(ctm);
                if (IsSvg(referenced, "symbol"))
                {
                    if (SvgLengths.Numbers((string?)referenced.Attribute("viewBox")) is [var vx, var vy, var vw, var vh] && vw > 0 && vh > 0
                        && SvgLengths.Parse((string?)element.Attribute("width")) is { } w && SvgLengths.Parse((string?)element.Attribute("height")) is { } h)
                    {
                        placed = ViewBoxTransform(new Box(vx, vy, vw, vh), w, h, (string?)referenced.Attribute("preserveAspectRatio")).Then(placed);
                    }

                    var symbolStyle = style.With(_sheet.Declarations(referenced), Diagonal());
                    return Group(element, Children(referenced, placed, symbolStyle, depth));
                }

                var copy = Element(referenced, placed, style, depth + 1);
                return copy is null || element.Attribute("id") is null ? copy : copy with { Name = NameOf(element, copy.Name) };
            }
            finally
            {
                _following.Remove(referenced);
            }
        }

        private Layer? Shape(XElement element, string kind, Affine ctm, SvgStyle style)
        {
            double Attr(string attribute, double percentOf) => SvgLengths.Parse((string?)element.Attribute(attribute), percentOf) ?? 0;
            var (vw, vh) = _viewport;
            switch (kind)
            {
                case "rect":
                {
                    var (x, y, w, h) = (Attr("x", vw), Attr("y", vh), Attr("width", vw), Attr("height", vh));
                    if (w <= 0 || h <= 0)
                    {
                        return null;
                    }

                    var rx = SvgLengths.Parse((string?)element.Attribute("rx"), vw);
                    var ry = SvgLengths.Parse((string?)element.Attribute("ry"), vh);
                    var (cornerX, cornerY) = (Math.Clamp(rx ?? ry ?? 0, 0, w / 2), Math.Clamp(ry ?? rx ?? 0, 0, h / 2));
                    return Box(element, new Box(x, y, w, h), cornerX, cornerY, ctm, style, ellipse: false);
                }

                case "circle":
                {
                    var r = Attr("r", Math.Sqrt(((vw * vw) + (vh * vh)) / 2));
                    return r <= 0 ? null : Box(element, new Box(Attr("cx", vw) - r, Attr("cy", vh) - r, 2 * r, 2 * r), 0, 0, ctm, style, ellipse: true);
                }

                case "ellipse":
                {
                    var (rx, ry) = (Attr("rx", vw), Attr("ry", vh));
                    return rx <= 0 || ry <= 0 ? null : Box(element, new Box(Attr("cx", vw) - rx, Attr("cy", vh) - ry, 2 * rx, 2 * ry), 0, 0, ctm, style, ellipse: true);
                }

                case "line":
                {
                    var from = new PointD(Attr("x1", vw), Attr("y1", vh));
                    var to = new PointD(Attr("x2", vw), Attr("y2", vh));
                    return PathShape(element, [new RawFigure(from, [RawSegment.Line(to)], false)], ctm, style with { Fill = SvgPaint.None });
                }

                case "polyline" or "polygon":
                {
                    var numbers = SvgLengths.Numbers((string?)element.Attribute("points"));
                    if (numbers.Count < 4)
                    {
                        return null;
                    }

                    var points = Enumerable.Range(0, numbers.Count / 2).Select(i => new PointD(numbers[2 * i], numbers[(2 * i) + 1])).ToList();
                    var figure = new RawFigure(points[0], [.. points.Skip(1).Select(RawSegment.Line)], kind == "polygon");
                    return PathShape(element, [figure], ctm, style);
                }

                default:
                    return PathShape(element, SvgPathData.Parse((string?)element.Attribute("d")), ctm, style);
            }
        }

        /// <summary>
        /// A rectangle or ellipse. While nothing skews it, it stays a rectangle or ellipse layer, turned and sized
        /// to match; otherwise it becomes a path.
        /// </summary>
        private Layer? Box(XElement element, Box box, double cornerX, double cornerY, Affine ctm, SvgStyle style, bool ellipse)
        {
            var figures = ellipse ? EllipseFigures(box) : RectangleFigures(box, cornerX, cornerY);
            if (Decompose(ctm) is not var (sx, sy, rotation) || (!ellipse && cornerX > 0 && !Near(cornerX * sx, cornerY * Math.Abs(sy))))
            {
                return PathShape(element, figures, ctm, style);
            }

            var origin = ctm.Apply(new PointD(box.X, box.Y));
            var transform = new Transform(Points(origin.X), Points(origin.Y), rotation, 1, Math.Sign(sy));
            var (width, height) = (Points(box.Width * sx), Points(box.Height * Math.Abs(sy)));
            var outline = new Outline(figures, box);
            var paints = Paints(outline, ctm, Affine.Of(transform), style);
            if (paints is null)
            {
                return null;
            }

            var (fill, stroke, opacity) = paints.Value;
            Layer layer = ellipse
                ? new EllipseLayer(LayerId.New(), NameOf(element, _names.Ellipse), transform, opacity, style.Visible, false, fill, stroke, width, height)
                : new RectangleLayer(LayerId.New(), NameOf(element, _names.Rectangle), transform, opacity, style.Visible, false, fill, stroke, width, height, Points(cornerX * sx));
            return layer;
        }

        private PathLayer? PathShape(XElement element, List<RawFigure> figures, Affine ctm, SvgStyle style)
        {
            if (figures.Count == 0)
            {
                return null;
            }

            var outline = new Outline(figures, SvgImport.Box.Around(figures.SelectMany(f => f.Points())));
            var paints = Paints(outline, ctm, Affine.Identity, style);
            if (paints is null)
            {
                return null;
            }

            var (fill, stroke, opacity) = paints.Value;
            var path = Geometry(figures.Select(f => f.Map(ctm)), style.FillRule);
            return new PathLayer(LayerId.New(), NameOf(element, _names.Path), Transform.Identity, opacity, style.Visible, false, fill, stroke, path);
        }

        /// <summary>
        /// The fill and outline of a shape whose own coordinates map to the card through <paramref name="layer"/>,
        /// and the opacity that carries any transparency a flat colour can't. Null when it paints nothing at all.
        /// </summary>
        private (Paint? Fill, Stroke? Stroke, double Opacity)? Paints(Outline outline, Affine ctm, Affine layer, SvgStyle style)
        {
            var toLayer = layer.Invert() ?? Affine.Identity;
            var fill = Paint(style.Fill, style.FillOpacity, style, outline, ctm, toLayer, out var fillAlpha);
            var strokeAlpha = 1.0;
            var strokePaint = style.StrokeWidth > 0 ? Paint(style.Stroke, style.StrokeOpacity, style, outline, ctm, toLayer, out strokeAlpha) : null;

            if (fill is null && strokePaint is null)
            {
                return null;
            }

            var scale = Math.Sqrt(Math.Abs(ctm.Determinant));
            var stroke = strokePaint is null
                ? null
                : new Stroke(strokePaint, Points(style.StrokeWidth * scale), style.Join, style.Cap, [.. style.Dashes.Select(d => Points(d * scale))]);

            // A flat colour has no transparency of its own, so the layer carries it. When fill and outline differ,
            // the fill's wins: it is usually most of what shows.
            var opacity = fill is not null ? fillAlpha : strokeAlpha;
            return (fill, stroke, opacity);
        }

        private Paint? Paint(SvgPaint paint, double opacity, SvgStyle style, Outline outline, Affine ctm, Affine toLayer, out double alpha)
        {
            alpha = 1;
            switch (paint)
            {
                case ColourPaint c:
                    alpha = opacity * c.Alpha;
                    return new SolidPaint(c.Colour);
                case CurrentColourPaint:
                    alpha = opacity * style.Colour.Alpha;
                    return new SolidPaint(style.Colour.Colour);
                case ReferencePaint r when _ids.TryGetValue(r.Id, out var server):
                    if (IsSvg(server, "linearGradient") || IsSvg(server, "radialGradient"))
                    {
                        return Gradient(server, opacity, outline, ctm, toLayer, out alpha);
                    }

                    if (IsSvg(server, "pattern"))
                    {
                        Count(SvgLeftOut.Pattern);
                    }

                    return r.Fallback is { } fallback ? Paint(fallback, opacity, style, outline, ctm, toLayer, out alpha) : null;
                case ReferencePaint r:
                    return r.Fallback is { } missing ? Paint(missing, opacity, style, outline, ctm, toLayer, out alpha) : null;
                default:
                    return null;
            }
        }

        /// <summary>A gradient, with its geometry carried from the shape's user units into the layer's own.</summary>
        private Paint? Gradient(XElement gradient, double opacity, Outline outline, Affine ctm, Affine toLayer, out double alpha)
        {
            alpha = 1;
            var chain = GradientChain(gradient);
            string? Attr(string name) => chain.Select(g => (string?)g.Attribute(name)).FirstOrDefault(v => v is not null);
            var stops = Stops(chain, opacity);
            if (stops.Count == 0)
            {
                return null;
            }

            if (stops.Count == 1)
            {
                alpha = stops[0].Opacity;
                return new SolidPaint(stops[0].Colour);
            }

            var bounding = Attr("gradientUnits") != "userSpaceOnUse";
            if (bounding && (outline.Bounds.Width <= 0 || outline.Bounds.Height <= 0))
            {
                return null; // a bounding-box gradient on a flat shape paints nothing
            }

            var units = bounding ? outline.Bounds.UnitSquare : Affine.Identity;
            var map = SvgTransforms.Parse(Attr("gradientTransform")).Then(units).Then(ctm).Then(toLayer);
            double Coordinate(string name, string fallback, double percentOf)
            {
                var text = Attr(name) ?? fallback;
                return bounding ? SvgLengths.Fraction(text) ?? 0 : SvgLengths.Parse(text, percentOf) ?? 0;
            }

            var (vw, vh) = _viewport;
            LengthPoint ToLength(PointD p) => new(Points(p.X), Points(p.Y));
            if (gradient.Name.LocalName == "linearGradient")
            {
                var start = map.Apply(new PointD(Coordinate("x1", "0%", vw), Coordinate("y1", "0%", vh)));
                var end = map.Apply(new PointD(Coordinate("x2", "100%", vw), Coordinate("y2", "0%", vh)));
                return new LinearGradient(ToLength(start), ToLength(end), [.. stops]);
            }

            var centre = map.Apply(new PointD(Coordinate("cx", "50%", vw), Coordinate("cy", "50%", vh)));
            var radius = Coordinate("r", "50%", Diagonal()) * Math.Sqrt(Math.Abs(map.Determinant));
            return new RadialGradient(ToLength(centre), Points(radius), [.. stops]);
        }

        /// <summary>The gradient and those it borrows from through <c>href</c>, nearest first.</summary>
        private List<XElement> GradientChain(XElement gradient)
        {
            var chain = new List<XElement> { gradient };
            var current = gradient;
            while (SvgReferences.Id((string?)current.Attribute(XLink + "href") ?? (string?)current.Attribute("href")) is { } id
                && _ids.TryGetValue(id, out var next) && !chain.Contains(next)
                && (IsSvg(next, "linearGradient") || IsSvg(next, "radialGradient")))
            {
                chain.Add(next);
                current = next;
            }

            return chain;
        }

        private List<GradientStop> Stops(List<XElement> chain, double opacity)
        {
            // Stops come from the nearest gradient in the chain that has any.
            var elements = chain.Select(g => g.Elements().Where(e => IsSvg(e, "stop")).ToList()).FirstOrDefault(s => s.Count > 0) ?? [];
            var stops = new List<GradientStop>();
            var last = 0.0;
            foreach (var element in elements)
            {
                var declared = _sheet.Declarations(element);
                var offset = Math.Clamp(SvgLengths.Fraction((string?)element.Attribute("offset")) ?? 0, 0, 1);
                last = Math.Max(last, offset);
                var colour = declared.TryGetValue("stop-color", out var text) ? SvgColours.Colour(text) : null;
                if (text?.Trim() == "currentColor")
                {
                    colour = SvgStyle.Initial.With(declared, 0).Colour;
                }

                colour ??= new ColourPaint(RgbColour.Black);
                var stopOpacity = declared.TryGetValue("stop-opacity", out var o) ? SvgStyle.Opacity(o) ?? 1 : 1;
                stops.Add(new GradientStop(last, colour.Colour, stopOpacity * colour.Alpha * opacity));
            }

            return stops;
        }

        /// <summary>
        /// The layer inside a clipping group whose first layer is the clip path's outline, as Illustrator's clipping
        /// masks are. The outline is measured in the clipped element's own user units, transform included.
        /// </summary>
        private Layer Clipped(Layer layer, XElement clip, XElement element, Affine ctm, SvgStyle style)
        {
            var figures = new List<RawFigure>();
            var rule = FillRule.NonZero;
            var clipCtm = SvgTransforms.Parse((string?)clip.Attribute("transform")).Then(ctm);
            if ((string?)clip.Attribute("clipPathUnits") == "objectBoundingBox")
            {
                if (BoundsOf(element) is not { } bounds)
                {
                    return layer;
                }

                clipCtm = bounds.UnitSquare.Then(clipCtm);
            }

            foreach (var part in clip.Elements())
            {
                var shape = IsSvg(part, "use") && SvgReferences.Id((string?)part.Attribute(XLink + "href") ?? (string?)part.Attribute("href")) is { } id
                    ? _ids.GetValueOrDefault(id)
                    : part;
                if (shape is null)
                {
                    continue;
                }

                var partStyle = style.With(_sheet.Declarations(part), Diagonal()).With(_sheet.Declarations(shape), Diagonal());
                var partCtm = SvgTransforms.Parse((string?)shape.Attribute("transform"))
                    .Then(shape == part ? Affine.Identity : UseOffset(part))
                    .Then(clipCtm);
                if (Outlines(shape) is { } outline)
                {
                    figures.AddRange(outline.Select(f => f.Map(partCtm)));
                    rule = partStyle.ClipRule;
                }
            }

            var mask = new PathLayer(LayerId.New(), NameOf(clip, _names.Path), Transform.Identity, 1, true, false, null, null, Geometry(figures, rule));
            return new GroupLayer(LayerId.New(), _names.ClipGroup, Transform.Identity, 1, layer.Visible, false, [mask, layer with { Visible = true }], Clips: true);
        }

        /// <summary>Where a use moves its copy: by its x and y, then by its own transform.</summary>
        private static Affine UseOffset(XElement use) =>
            Affine.Translation(SvgLengths.Parse((string?)use.Attribute("x")) ?? 0, SvgLengths.Parse((string?)use.Attribute("y")) ?? 0)
                .Then(SvgTransforms.Parse((string?)use.Attribute("transform")));

        /// <summary>The outline of a basic shape in its user units, ignoring its paint; null for anything else.</summary>
        private List<RawFigure>? Outlines(XElement shape)
        {
            double Attr(string attribute) => SvgLengths.Parse((string?)shape.Attribute(attribute), _viewport.Width) ?? 0;
            switch (shape.Name.LocalName)
            {
                case "path":
                    return SvgPathData.Parse((string?)shape.Attribute("d"));
                case "rect":
                    var (w, h) = (Attr("width"), Attr("height"));
                    var rx = SvgLengths.Parse((string?)shape.Attribute("rx"));
                    var ry = SvgLengths.Parse((string?)shape.Attribute("ry"));
                    return w <= 0 || h <= 0 ? null : RectangleFigures(new Box(Attr("x"), Attr("y"), w, h), Math.Clamp(rx ?? ry ?? 0, 0, w / 2), Math.Clamp(ry ?? rx ?? 0, 0, h / 2));
                case "circle":
                    var r = Attr("r");
                    return r <= 0 ? null : EllipseFigures(new Box(Attr("cx") - r, Attr("cy") - r, 2 * r, 2 * r));
                case "ellipse":
                    var (erx, ery) = (Attr("rx"), Attr("ry"));
                    return erx <= 0 || ery <= 0 ? null : EllipseFigures(new Box(Attr("cx") - erx, Attr("cy") - ery, 2 * erx, 2 * ery));
                case "polygon" or "polyline":
                    var n = SvgLengths.Numbers((string?)shape.Attribute("points"));
                    if (n.Count < 4)
                    {
                        return null;
                    }

                    var points = Enumerable.Range(0, n.Count / 2).Select(i => new PointD(n[2 * i], n[(2 * i) + 1])).ToList();
                    return [new RawFigure(points[0], [.. points.Skip(1).Select(RawSegment.Line)], true)];
                default:
                    return null;
            }
        }

        /// <summary>An element's bounds in its own user units, for masks measured against them.</summary>
        private Box? BoundsOf(XElement element)
        {
            var points = (Outlines(element) ?? [.. element.Descendants().SelectMany(e => Outlines(e) ?? [])]).SelectMany(f => f.Points()).ToList();
            return points.Count == 0 ? null : SvgImport.Box.Around(points);
        }

        /// <summary>
        /// The layer's name: its name in Inkscape or Illustrator, else its id, else what a new layer of its kind is called.
        /// </summary>
        private string NameOf(XElement element, string fallback)
        {
            if ((string?)element.Attribute(Inkscape + "label") is { Length: > 0 } label)
            {
                return label;
            }

            if ((string?)element.Attribute("data-name") is { Length: > 0 } dataName)
            {
                return dataName;
            }

            if ((string?)element.Attribute("id") is not { Length: > 0 } id)
            {
                return fallback;
            }

            if (_illustrator)
            {
                // Illustrator writes spaces as _, other characters as _xHH_, and _N_ after repeated names.
                id = IllustratorDuplicate().Replace(id, string.Empty);
            }

            var name = IllustratorEscape().Replace(id, m =>
                m.Groups[1].Success ? ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString() : _illustrator ? " " : "_").Trim();
            return name.Length > 0 ? name : fallback;
        }

        private void Count(SvgLeftOut what) => _leftOut[what] = _leftOut.GetValueOrDefault(what) + 1;
    }

    private static bool IsSvg(XElement element, string localName) =>
        element.Name.LocalName == localName && (element.Name.Namespace == SvgNamespace || element.Name.Namespace == XNamespace.None);

    /// <summary>
    /// The transform as a scale along x and y followed by a turn (and any move), or null when it skews or
    /// flattens. The x scale is always positive; a mirror image shows as a negative y scale.
    /// </summary>
    internal static (double ScaleX, double ScaleY, double Rotation)? Decompose(Affine m)
    {
        var sx = Math.Sqrt((m.M11 * m.M11) + (m.M12 * m.M12));
        if (sx < 1e-12)
        {
            return null;
        }

        var angle = Math.Atan2(m.M12, m.M11);
        var sy = m.Determinant / sx;
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        if (Math.Abs(sy) < 1e-12 || !Near(m.M21, -sy * sin) || !Near(m.M22, sy * cos))
        {
            return null;
        }

        var degrees = angle * 180 / Math.PI;
        return (sx, sy, Math.Abs(degrees) < 1e-9 ? 0 : degrees);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    private static Length Points(double points) => Length.From(points, LengthUnit.Point);

    private static PathGeometry Geometry(IEnumerable<RawFigure> figures, FillRule rule)
    {
        LengthPoint P(PointD p) => new(Points(p.X), Points(p.Y));
        return new PathGeometry(
            [.. figures.Select(f => new PathFigure(
                P(f.Start),
                [.. f.Segments.Select(s => s.Control1 is { } c1 ? (PathSegment)new CubicSegment(P(c1), P(s.Control2!.Value), P(s.To)) : new LineSegment(P(s.To)))],
                f.Closed))],
            rule);
    }

    /// <summary>A rectangle's outline, with elliptical corners when it has them.</summary>
    private static List<RawFigure> RectangleFigures(Box b, double rx, double ry)
    {
        if (rx <= 0 || ry <= 0)
        {
            return [new RawFigure(new PointD(b.X, b.Y), [
                RawSegment.Line(new PointD(b.X + b.Width, b.Y)),
                RawSegment.Line(new PointD(b.X + b.Width, b.Y + b.Height)),
                RawSegment.Line(new PointD(b.X, b.Y + b.Height))], true)];
        }

        var (right, bottom) = (b.X + b.Width, b.Y + b.Height);
        var segments = new List<RawSegment>();
        void Corner(PointD from, PointD to) => segments.AddRange(SvgPathData.Arc(from, rx, ry, 0, false, true, to));
        segments.Add(RawSegment.Line(new PointD(right - rx, b.Y)));
        Corner(new PointD(right - rx, b.Y), new PointD(right, b.Y + ry));
        segments.Add(RawSegment.Line(new PointD(right, bottom - ry)));
        Corner(new PointD(right, bottom - ry), new PointD(right - rx, bottom));
        segments.Add(RawSegment.Line(new PointD(b.X + rx, bottom)));
        Corner(new PointD(b.X + rx, bottom), new PointD(b.X, bottom - ry));
        segments.Add(RawSegment.Line(new PointD(b.X, b.Y + ry)));
        Corner(new PointD(b.X, b.Y + ry), new PointD(b.X + rx, b.Y));
        return [new RawFigure(new PointD(b.X + rx, b.Y), segments, true)];
    }

    /// <summary>An ellipse's outline as four quarter curves, starting at the right and going clockwise (y down).</summary>
    private static List<RawFigure> EllipseFigures(Box b)
    {
        var (rx, ry) = (b.Width / 2, b.Height / 2);
        var (cx, cy) = (b.X + rx, b.Y + ry);
        var start = new PointD(cx + rx, cy);
        var segments = new List<RawSegment>();
        segments.AddRange(SvgPathData.Arc(start, rx, ry, 0, false, true, new PointD(cx, cy + ry)));
        segments.AddRange(SvgPathData.Arc(new PointD(cx, cy + ry), rx, ry, 0, false, true, new PointD(cx - rx, cy)));
        segments.AddRange(SvgPathData.Arc(new PointD(cx - rx, cy), rx, ry, 0, false, true, new PointD(cx, cy - ry)));
        segments.AddRange(SvgPathData.Arc(new PointD(cx, cy - ry), rx, ry, 0, false, true, start));
        return [new RawFigure(start, segments, true)];
    }
}
