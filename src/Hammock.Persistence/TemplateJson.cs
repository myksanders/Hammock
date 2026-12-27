using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>
/// How templates and rules are written in project files (format 2, ADR 0017; bindings, format 6, ADR 0025; show
/// conditions and folders, format 7, ADR 0027). Lengths are exact millimetres
/// ("12.5mm"), points are [x, y], colours say their space ({"rgb": "#FF8800"}, {"cmyk": [0, 0, 0, 100]}), and
/// path outlines are SVG-like text in millimetres ("M0 0 L10 0 C… Z").
/// </summary>
internal static class TemplateJson
{
    private static readonly Names<LineJoin> Joins = new([(LineJoin.Miter, "miter"), (LineJoin.Round, "round"), (LineJoin.Bevel, "bevel")]);
    private static readonly Names<LineCap> Caps = new([(LineCap.Butt, "butt"), (LineCap.Round, "round"), (LineCap.Square, "square")]);
    private static readonly Names<FillRule> FillRules = new([(FillRule.NonZero, "nonZero"), (FillRule.EvenOdd, "evenOdd")]);
    private static readonly Names<ReminderUse> ReminderUses = new([(ReminderUse.Never, "never"), (ReminderUse.FirstUse, "firstUse"), (ReminderUse.EveryUse, "everyUse")]);
    private static readonly Names<SymbolPlacement> Placements = new([(SymbolPlacement.Baseline, "baseline"), (SymbolPlacement.Centred, "centred")]);

    private static readonly Names<ImageFit> Fits = new([(ImageFit.Fill, "fill"), (ImageFit.Fit, "fit"), (ImageFit.Manual, "manual")]);
    private static readonly Names<PictureScaling> Scalings = new([(PictureScaling.Smooth, "smooth"), (PictureScaling.Pixels, "pixels")]);
    private static readonly Names<LayerBlend> Blends = new([
        (LayerBlend.Normal, "normal"), (LayerBlend.Darken, "darken"), (LayerBlend.Multiply, "multiply"), (LayerBlend.ColourBurn, "colourBurn"),
        (LayerBlend.Lighten, "lighten"), (LayerBlend.Screen, "screen"), (LayerBlend.ColourDodge, "colourDodge"),
        (LayerBlend.Overlay, "overlay"), (LayerBlend.SoftLight, "softLight"), (LayerBlend.HardLight, "hardLight"),
        (LayerBlend.Difference, "difference"), (LayerBlend.Exclusion, "exclusion"), (LayerBlend.Hue, "hue"),
        (LayerBlend.Saturation, "saturation"), (LayerBlend.Colour, "colour"), (LayerBlend.Luminosity, "luminosity")]);

    private static readonly Names<FoilKind> Foils = new([
        (FoilKind.Silver, "silver"), (FoilKind.Gold, "gold"), (FoilKind.Holographic, "holographic"), (FoilKind.Coloured, "coloured")]);

    private static readonly Names<FoilPattern> FoilPatterns = new([
        (FoilPattern.Plain, "plain"), (FoilPattern.Sparkle, "sparkle"), (FoilPattern.Rays, "rays"), (FoilPattern.Cracked, "cracked")]);

    // A layer's finishes are listed, so foil and raised can go together.
    private static readonly (LayerFinish Finish, string Name)[] FinishNames =
        [(LayerFinish.Foil, "foil"), (LayerFinish.Gloss, "gloss"), (LayerFinish.Raised, "raised")];

    private static readonly Names<RgbSpace> Spaces = new([(RgbSpace.Srgb, "sRGB"), (RgbSpace.AdobeRgb, "adobeRGB")]);
    private static readonly Names<TextAlignment> Alignments = new([
        (TextAlignment.Left, "left"), (TextAlignment.Centre, "centre"), (TextAlignment.Right, "right"), (TextAlignment.Justify, "justify")]);
    private static readonly Names<VerticalAlignment> VerticalAlignments = new([
        (VerticalAlignment.Top, "top"), (VerticalAlignment.Middle, "middle"), (VerticalAlignment.Bottom, "bottom")]);
    private static readonly Names<Test> Tests = new([
        (Test.Is, "is"), (Test.IsNot, "isNot"), (Test.IsOneOf, "isOneOf"), (Test.Contains, "contains"),
        (Test.IsEmpty, "isEmpty"), (Test.IsNotEmpty, "isNotEmpty"), (Test.LessThan, "lessThan"),
        (Test.LessOrEqual, "lessOrEqual"), (Test.GreaterThan, "greaterThan"), (Test.GreaterOrEqual, "greaterOrEqual")]);
    private static readonly Names<BoundProperty> Properties = new([
        (BoundProperty.Opacity, "opacity"), (BoundProperty.Fill, "fill"),
        (BoundProperty.StrokeColour, "strokeColour"), (BoundProperty.TextColour, "textColour")]);

    // --- Writing ---

    public static void WriteTemplate(Utf8JsonWriter w, Template template)
    {
        w.WriteString("id", template.Id.ToString());
        w.WriteString("name", template.Name);
        w.WriteString("width", LengthText.FormatExact(template.Size.Width));
        w.WriteString("height", LengthText.FormatExact(template.Size.Height));
        w.WriteString("bleed", LengthText.FormatExact(template.Bleed));
        w.WriteString("safeMargin", LengthText.FormatExact(template.SafeMargin));
        WriteLayers(w, "layers", template.Layers);

        // Left out when there are none, so a template without bindings reads as it did before format 6.
        if (!template.Bindings.IsEmpty)
        {
            w.WriteStartArray("bindings");
            foreach (var binding in template.Bindings)
            {
                w.WriteStartObject();
                w.WriteString("layer", binding.Layer.ToString());
                w.WriteString("property", Properties.Name(binding.Property));
                w.WriteString("field", binding.Field.ToString());
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        // Left out when there are none, so a template without them reads as it did before format 7.
        if (!template.ShowConditions.IsEmpty)
        {
            w.WriteStartArray("showWhen");
            foreach (var condition in template.ShowConditions)
            {
                w.WriteStartObject();
                w.WriteString("layer", condition.Layer.ToString());
                WriteCondition(w, condition.When);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        // Left out when on, as every template before format 10 was.
        if (!template.Reminders)
        {
            w.WriteBoolean("reminders", false);
        }

        // Left out when there are none, so a template without them reads as it did before format 12.
        if (!template.Guides.IsEmpty)
        {
            w.WriteStartArray("guides");
            foreach (var guide in template.Guides)
            {
                w.WriteStartObject();
                w.WriteString("axis", guide.Axis == GuideAxis.Vertical ? "vertical" : "horizontal");
                w.WriteString("at", LengthText.FormatExact(guide.At));
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        // Left out when it has none, as every template before format 13 (decision X).
        if (template.Back is { } back)
        {
            w.WriteString("back", back.ToString());
        }

        // Left out when no layer has a look, as every template before format 14.
        if (!template.Looks.IsEmpty)
        {
            LookJson.WriteLooks(w, template.Looks);
        }

        w.WriteStartArray("rules");
        foreach (var rule in template.Rules)
        {
            w.WriteStartObject();
            WriteCondition(w, rule.When);
            w.WriteStartArray("changes");
            foreach (var change in rule.Changes)
            {
                WriteChange(w, change);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>A set's choice of template, in project.json; nothing when it has none.</summary>
    public static void WriteSetTemplates(Utf8JsonWriter w, CardSet set)
    {
        if (set.Template is { } template)
        {
            w.WriteString("template", template.ToString());
        }

        if (!set.TemplateRules.IsEmpty)
        {
            w.WriteStartArray("templateRules");
            foreach (var rule in set.TemplateRules)
            {
                w.WriteStartObject();
                WriteCondition(w, rule.When);
                w.WriteString("template", rule.Template.ToString());
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }
    }

    /// <summary>A symbol (ADR 0030): its name, natural size, how it sits in text, and its picture or drawing.</summary>
    internal static void WriteSymbol(Utf8JsonWriter w, Symbol symbol)
    {
        w.WriteStartObject();
        w.WriteString("id", symbol.Id.ToString());
        w.WriteString("name", symbol.Name);
        w.WriteString("width", LengthText.FormatExact(symbol.Width));
        w.WriteString("height", LengthText.FormatExact(symbol.Height));
        if (symbol.Placement != SymbolPlacement.Baseline)
        {
            w.WriteString("placement", Placements.Name(symbol.Placement));
        }

        if (symbol.Scale != 1)
        {
            w.WriteNumber("scale", symbol.Scale);
        }

        if (symbol.Tint)
        {
            w.WriteBoolean("tint", true);
        }

        switch (symbol.Art)
        {
            case PictureArt picture:
                w.WriteString("asset", picture.Asset);
                break;
            case DrawnArt drawn:
                WriteLayers(w, "layers", drawn.Layers);
                break;
        }

        w.WriteEndObject();
    }

    internal static Symbol ReadSymbol(Reader r)
    {
        SymbolArt art = r.Has("asset") ? new PictureArt(r.String("asset"))
            : r.Has("layers") ? new DrawnArt(ReadLayers(r, r.Array("layers"), "layers"))
            : throw r.Fail("A symbol needs an \"asset\" or \"layers\".");
        return new Symbol(r.SymbolId("id"), r.String("name"), art, r.AnyLength("width"), r.AnyLength("height"))
        {
            Placement = r.Has("placement") ? r.Name("placement", Placements.Values) : SymbolPlacement.Baseline,
            Scale = r.Has("scale") ? r.Double("scale") : 1,
            Tint = r.Has("tint") && r.Bool("tint"),
        };
    }

    private static void WriteLayers(Utf8JsonWriter w, string key, ValueList<Layer> layers)
    {
        w.WriteStartArray(key);
        foreach (var layer in layers)
        {
            WriteLayer(w, layer);
        }

        w.WriteEndArray();
    }

    private static void WriteLayer(Utf8JsonWriter w, Layer layer)
    {
        w.WriteStartObject();
        w.WriteString("id", layer.Id.ToString());
        w.WriteString("type", layer switch
        {
            GroupLayer => "group",
            RectangleLayer => "rectangle",
            EllipseLayer => "ellipse",
            PathLayer => "path",
            ImageLayer => "image",
            ArtFrameLayer => "artFrame",
            TextLayer => "text",
            _ => throw new NotSupportedException($"No file format for {layer.GetType().Name}."),
        });
        w.WriteString("name", layer.Name);
        w.WriteString("x", LengthText.FormatExact(layer.Transform.X));
        w.WriteString("y", LengthText.FormatExact(layer.Transform.Y));

        // Rotation and scale are written only when used, so most layers stay short.
        if (layer.Transform.Rotation != 0)
        {
            w.WriteNumber("rotation", layer.Transform.Rotation);
        }

        if (layer.Transform.ScaleX != 1 || layer.Transform.ScaleY != 1)
        {
            w.WriteNumber("scaleX", layer.Transform.ScaleX);
            w.WriteNumber("scaleY", layer.Transform.ScaleY);
        }

        w.WriteNumber("opacity", layer.Opacity);

        // Left out when normal, as every layer before format 16 was.
        if (layer.Blend != LayerBlend.Normal)
        {
            w.WriteString("blend", Blends.Name(layer.Blend));
        }

        // Left out by a layer that is plain ink, as every layer before format 20 was.
        if (layer.Finish != LayerFinish.None)
        {
            WriteFinish(w, layer.Finish);
        }

        if (layer.LetsFinishesThrough)
        {
            w.WriteBoolean("letsFinishesThrough", true);
        }

        w.WriteBoolean("visible", layer.Visible);
        w.WriteBoolean("locked", layer.Locked);

        switch (layer)
        {
            case GroupLayer g:
                w.WriteBoolean("clips", g.Clips);
                if (g.IsFolder)
                {
                    w.WriteBoolean("folder", true);
                }

                WriteLayers(w, "layers", g.Layers);
                break;
            case RectangleLayer r:
                WriteSize(w, r.Width, r.Height);
                w.WriteString("cornerRadius", LengthText.FormatExact(r.CornerRadius));
                WriteFillAndStroke(w, r);
                break;
            case EllipseLayer e:
                WriteSize(w, e.Width, e.Height);
                WriteFillAndStroke(w, e);
                break;
            case PathLayer p:
                w.WriteString("path", PathText.Format(p.Path));
                w.WriteString("fillRule", FillRules.Name(p.Path.FillRule));
                WriteMirror(w, p.Mirror); // format 17
                WriteFillAndStroke(w, p);
                break;
            case ImageLayer i:
                w.WriteString("asset", i.Asset);
                WriteSize(w, i.Width, i.Height);
                w.WriteString("fit", Fits.Name(i.Fit));
                WriteScaling(w, i.Scaling);
                break;
            case ArtFrameLayer a:
                WriteSize(w, a.Width, a.Height);
                w.WriteString("fit", Fits.Name(a.Fit));
                WritePoint(w, "offset", a.Offset);
                w.WriteNumber("scale", a.Scale);
                WriteScaling(w, a.Scaling);
                break;
            case TextLayer t:
                WriteSize(w, t.Width, t.Height);
                WriteParagraphs(w, t.Paragraphs);
                WriteFit(w, t.Fit);
                WriteStroke(w, t.Stroke); // format 16
                break;
        }

        w.WriteEndObject();
    }

    // A symmetrical path's axes, in its own space; left out for any other, as before format 17.
    private static void WriteMirror(Utf8JsonWriter w, PathMirror? mirror)
    {
        if (mirror is null)
        {
            return;
        }

        w.WriteStartObject("mirror");
        if (mirror.X is { } x)
        {
            w.WriteString("x", LengthText.FormatExact(x));
        }

        if (mirror.Y is { } y)
        {
            w.WriteString("y", LengthText.FormatExact(y));
        }

        w.WriteEndObject();
    }

    // Left out when smooth, as every picture before format 16 was.
    private static void WriteScaling(Utf8JsonWriter w, PictureScaling scaling)
    {
        if (scaling != PictureScaling.Smooth)
        {
            w.WriteString("scaling", Scalings.Name(scaling));
        }
    }

    private static void WriteSize(Utf8JsonWriter w, Length width, Length height)
    {
        w.WriteString("width", LengthText.FormatExact(width));
        w.WriteString("height", LengthText.FormatExact(height));
    }

    private static void WriteFillAndStroke(Utf8JsonWriter w, ShapeLayer shape)
    {
        if (shape.Fill is { } fill)
        {
            w.WritePropertyName("fill");
            WritePaint(w, fill);
        }

        WriteStroke(w, shape.Stroke);
    }

    private static void WriteStroke(Utf8JsonWriter w, Stroke? line)
    {
        if (line is { } stroke)
        {
            w.WriteStartObject("stroke");
            w.WritePropertyName("paint");
            WritePaint(w, stroke.Paint);
            w.WriteString("width", LengthText.FormatExact(stroke.Width));
            w.WriteString("join", Joins.Name(stroke.Join));
            w.WriteString("cap", Caps.Name(stroke.Cap));
            if (!stroke.Dashes.IsEmpty)
            {
                w.WriteStartArray("dashes");
                foreach (var dash in stroke.Dashes)
                {
                    w.WriteStringValue(LengthText.FormatExact(dash));
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }
    }

    private static void WriteParagraphs(Utf8JsonWriter w, ValueList<TextParagraph> paragraphs)
    {
        w.WriteStartArray("paragraphs");
        foreach (var paragraph in paragraphs)
        {
            w.WriteStartObject();
            WriteContent(w, "content", paragraph.Content);
            if (paragraph.Linked is { } linked)
            {
                w.WriteString("paragraphStyle", linked.ToString());
            }

            w.WritePropertyName("style");
            WriteStyle(w, paragraph.Style);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // The fit is left out when it is the default: top of the frame, no shrinking.
    private static void WriteFit(Utf8JsonWriter w, TextFit fit)
    {
        if (fit == TextFit.Default)
        {
            return;
        }

        w.WriteStartObject("fit");
        if (fit.VerticalAlignment != VerticalAlignment.Top)
        {
            w.WriteString("verticalAlign", VerticalAlignments.Name(fit.VerticalAlignment));
        }

        if (fit.ShrinkTo is { } shrink)
        {
            w.WriteNumber("shrinkTo", shrink);
        }

        w.WriteEndObject();
    }

    /// <summary>A paragraph's look, as an object; what is at its default (no spacing, no divider) is left out.</summary>
    internal static void WriteStyle(Utf8JsonWriter w, TextStyle style)
    {
        w.WriteStartObject();
        w.WriteString("font", style.FontFamily);
        if (style.Weight != TextStyle.Regular)
        {
            w.WriteNumber("weight", style.Weight);
        }

        if (style.Italic)
        {
            w.WriteBoolean("italic", true);
        }

        w.WriteString("size", LengthText.FormatExact(style.Size));
        w.WritePropertyName("colour");
        WriteColour(w, style.Colour);
        w.WriteString("align", Alignments.Name(style.Alignment));
        w.WriteNumber("leading", style.Leading);
        WriteLengthUnlessZero(w, "spaceBefore", style.SpaceBefore);
        WriteLengthUnlessZero(w, "spaceAfter", style.SpaceAfter);
        WriteLengthUnlessZero(w, "spaceBetween", style.SpaceBetween);
        if (style.Divider is { } divider)
        {
            w.WriteStartObject("divider");
            w.WritePropertyName("colour");
            WriteColour(w, divider.Colour);
            w.WriteString("thickness", LengthText.FormatExact(divider.Thickness));
            WriteLengthUnlessZero(w, "inset", divider.Inset);
            w.WriteEndObject();
        }

        if (style.RulesText)
        {
            w.WriteBoolean("rulesText", true);
        }

        if (style.Bullet != TextStyle.DefaultBullet)
        {
            w.WriteString("bullet", style.Bullet);
        }

        if (style.BulletIndent is { } indent)
        {
            w.WriteString("bulletIndent", LengthText.FormatExact(indent));
        }

        w.WriteEndObject();
    }

    /// <summary>
    /// A keyword of the glossary (ADR 0031): its name, other spellings, look, and reminder text with when it shows. The
    /// spellings and reminder are left out when there are none.
    /// </summary>
    internal static void WriteKeyword(Utf8JsonWriter w, Keyword keyword)
    {
        w.WriteStartObject();
        w.WriteString("id", keyword.Id.ToString());
        w.WriteString("name", keyword.Name);
        if (!keyword.Spellings.IsEmpty)
        {
            w.WriteStartArray("spellings");
            foreach (var spelling in keyword.Spellings)
            {
                w.WriteStringValue(spelling);
            }

            w.WriteEndArray();
        }

        w.WritePropertyName("style");
        WriteCharacterStyle(w, keyword.Style);
        if (keyword.Reminder.Length > 0)
        {
            w.WriteString("reminder", keyword.Reminder);
        }

        w.WriteString("showReminder", ReminderUses.Name(keyword.ShowReminder));
        w.WriteEndObject();
    }

    internal static Keyword ReadKeyword(Reader r) =>
        new(r.KeywordId("id"), r.String("name"), ReadCharacterStyle(r.Object(r.Json["style"], "style")))
        {
            Spellings = r.Has("spellings") ? [.. r.Array("spellings").Select((node, i) => r.StringValue(node, $"spellings[{i}]"))] : [],
            Reminder = r.Has("reminder") ? r.String("reminder") : string.Empty,
            ShowReminder = r.Name("showReminder", ReminderUses.Values),
        };

    /// <summary>
    /// A text rule (ADR 0032): its name, pattern and look; whether capitals are ignored and whether it is on only when they
    /// differ from the defaults; and the templates it is for only when it names some.
    /// </summary>
    internal static void WriteTextRule(Utf8JsonWriter w, TextRule rule)
    {
        w.WriteStartObject();
        w.WriteString("id", rule.Id.ToString());
        w.WriteString("name", rule.Name);
        w.WriteString("pattern", rule.Pattern);
        if (rule.IgnoreCase)
        {
            w.WriteBoolean("ignoreCase", true);
        }

        if (!rule.Enabled)
        {
            w.WriteBoolean("enabled", false);
        }

        if (rule.Templates is { } templates)
        {
            w.WriteStartArray("templates");
            foreach (var template in templates)
            {
                w.WriteStringValue(template.ToString());
            }

            w.WriteEndArray();
        }

        w.WritePropertyName("style");
        WriteCharacterStyle(w, rule.Style);
        w.WriteEndObject();
    }

    internal static TextRule ReadTextRule(Reader r) =>
        new(r.TextRuleId("id"), r.String("name"), r.String("pattern"), ReadCharacterStyle(r.Object(r.Json["style"], "style")))
        {
            IgnoreCase = r.Has("ignoreCase") && r.Bool("ignoreCase"),
            Enabled = !r.Has("enabled") || r.Bool("enabled"),
            Templates = r.Has("templates")
                ? [.. r.Array("templates").Select((node, i) => r.TemplateIdValue(node, $"templates[{i}]"))]
                : null,
        };

    /// <summary>How some words differ from their paragraph: only what it changes is written, so nothing gives <c>{}</c>.</summary>
    internal static void WriteCharacterStyle(Utf8JsonWriter w, CharacterStyle style)
    {
        w.WriteStartObject();
        if (style.FontFamily is { } family)
        {
            w.WriteString("font", family);
        }

        if (style.Weight is { } weight)
        {
            w.WriteNumber("weight", weight);
        }

        if (style.Italic is { } italic)
        {
            w.WriteBoolean("italic", italic);
        }

        if (style.Colour is { } colour)
        {
            w.WritePropertyName("colour");
            WriteColour(w, colour);
        }

        w.WriteEndObject();
    }

    internal static CharacterStyle ReadCharacterStyle(Reader s) => new(
        s.Has("font") ? s.String("font") : null,
        s.Has("weight") ? s.Int("weight") : null,
        s.Has("italic") ? s.Bool("italic") : null,
        s.Has("colour") ? ReadColour(s, s.Json["colour"], "colour") : null);

    private static void WriteLengthUnlessZero(Utf8JsonWriter w, string key, Length length)
    {
        if (length != Length.Zero)
        {
            w.WriteString(key, LengthText.FormatExact(length));
        }
    }

    private static void WritePaint(Utf8JsonWriter w, Paint paint)
    {
        w.WriteStartObject();
        switch (paint)
        {
            case SolidPaint s:
                w.WriteString("type", "solid");
                w.WritePropertyName("colour");
                WriteColour(w, s.Colour);
                break;
            case LinearGradient l:
                w.WriteString("type", "linear");
                WritePoint(w, "start", l.Start);
                WritePoint(w, "end", l.End);
                WriteStops(w, l.Stops);
                break;
            case RadialGradient r:
                w.WriteString("type", "radial");
                WritePoint(w, "centre", r.Centre);
                w.WriteString("radius", LengthText.FormatExact(r.Radius));
                WriteStops(w, r.Stops);
                break;
            default:
                throw new NotSupportedException($"No file format for {paint.GetType().Name}.");
        }

        w.WriteEndObject();
    }

    private static void WriteStops(Utf8JsonWriter w, ValueList<GradientStop> stops)
    {
        w.WriteStartArray("stops");
        foreach (var stop in stops)
        {
            w.WriteStartObject();
            w.WriteNumber("offset", stop.Offset);
            w.WritePropertyName("colour");
            WriteColour(w, stop.Colour);
            w.WriteNumber("opacity", stop.Opacity);

            // Left out when halfway, as every stop was before format 12.
            if (stop.Midpoint != GradientStop.EvenMidpoint)
            {
                w.WriteNumber("midpoint", stop.Midpoint);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    public static void WriteColour(Utf8JsonWriter w, Colour colour)
    {
        w.WriteStartObject();
        switch (colour)
        {
            case RgbColour rgb:
                w.WriteString("rgb", rgb.Hex);
                if (rgb.Space != RgbSpace.Srgb)
                {
                    w.WriteString("space", Spaces.Name(rgb.Space));
                }

                break;
            case CmykColour cmyk:
                w.WriteStartArray("cmyk");
                w.WriteNumberValue(cmyk.C);
                w.WriteNumberValue(cmyk.M);
                w.WriteNumberValue(cmyk.Y);
                w.WriteNumberValue(cmyk.K);
                w.WriteEndArray();
                break;
            case SwatchColour swatch:
                w.WriteString("swatch", swatch.Swatch.ToString());
                break;
            default:
                throw new NotSupportedException($"No file format for {colour.GetType().Name}.");
        }

        w.WriteEndObject();
    }

    /// <summary>Fixed words and fields, as a list of strings and <c>{"field": id}</c> objects.</summary>
    internal static void WriteContent(Utf8JsonWriter w, string key, ValueList<TextPart> parts)
    {
        w.WriteStartArray(key);
        foreach (var part in parts)
        {
            switch (part)
            {
                case LiteralText l:
                    w.WriteStringValue(l.Text);
                    break;
                case FieldText f:
                    w.WriteStartObject();
                    w.WriteString("field", f.Field.ToString());
                    w.WriteEndObject();
                    break;
                default:
                    throw new NotSupportedException($"No file format for {part.GetType().Name}.");
            }
        }

        w.WriteEndArray();
    }

    internal static void WritePoint(Utf8JsonWriter w, string key, LengthPoint point)
    {
        w.WriteStartArray(key);
        w.WriteStringValue(LengthText.FormatExact(point.X));
        w.WriteStringValue(LengthText.FormatExact(point.Y));
        w.WriteEndArray();
    }

    internal static void WriteCondition(Utf8JsonWriter w, Condition condition)
    {
        w.WriteStartArray("when");
        foreach (var clause in condition.AllOf)
        {
            w.WriteStartObject();
            w.WriteString("field", clause.Field.ToString());
            w.WriteString("test", Tests.Name(clause.Test));
            if (!clause.Values.IsEmpty)
            {
                w.WriteStartArray("values");
                foreach (var value in clause.Values)
                {
                    WriteValue(w, value);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteValue(Utf8JsonWriter w, FieldValue value)
    {
        switch (value)
        {
            case TextValue t:
                w.WriteStringValue(t.Text);
                break;
            case NumberValue n:
                w.WriteNumberValue(n.Number);
                break;
            case PlaceholderValue p:
                w.WriteStringValue(p.Text);
                break;
            case ChoiceValue c:
                w.WriteStringValue(c.Choice);
                break;
            case YesNoValue y:
                w.WriteBooleanValue(y.Value);
                break;
            default:
                throw new NotSupportedException($"A rule can't compare with {value.GetType().Name}.");
        }
    }

    private static void WriteChange(Utf8JsonWriter w, LayerChange change)
    {
        w.WriteStartObject();
        w.WriteString("layer", change.Layer.ToString());
        switch (change)
        {
            case ShowLayer s:
                w.WriteBoolean("visible", s.Visible);
                break;
            case SetFill f when f.Fill is null:
                w.WriteNull("fill");
                break;
            case SetFill f:
                w.WritePropertyName("fill");
                WritePaint(w, f.Fill!);
                break;
            case SetStrokePaint s:
                w.WritePropertyName("strokePaint");
                WritePaint(w, s.Paint);
                break;
            case SetTextColour t:
                w.WritePropertyName("textColour");
                WriteColour(w, t.Colour);
                break;
            case SetOpacity o:
                w.WriteNumber("opacity", o.Opacity);
                break;
            case SetFinish f:
                WriteFinish(w, f.Finish);
                break;
            default:
                throw new NotSupportedException($"No file format for {change.GetType().Name}.");
        }

        w.WriteEndObject();
    }

    // --- Reading ---

    public static Template ReadTemplate(Reader r, Schema schema)
    {
        var size = new PhysicalSize(r.Length("width"), r.Length("height"));
        var layers = ReadLayers(r, r.Array("layers"), "layers");
        var rules = r.Array("rules").Select((node, i) =>
        {
            var rule = r.Object(node, $"rules[{i}]");
            var changes = rule.Array("changes").Select((c, j) => ReadChange(rule.Object(c, $"rules[{i}].changes[{j}]")));
            return new VariantRule(ReadCondition(rule, schema), [.. changes]);
        });
        ValueList<Binding> bindings = r.Has("bindings")
            ? [.. r.Array("bindings").Select((node, i) =>
            {
                var b = r.Object(node, $"bindings[{i}]");
                var fieldId = b.FieldId("field");
                _ = schema.Find(fieldId) ?? throw b.Fail($"A binding uses field {fieldId}, which isn't in the schema.");
                return new Binding(b.LayerId("layer"), b.Name("property", Properties.Values), fieldId);
            })]
            : [];
        ValueList<ShowCondition> showWhen = r.Has("showWhen")
            ? [.. r.Array("showWhen").Select((node, i) =>
            {
                var c = r.Object(node, $"showWhen[{i}]");
                return new ShowCondition(c.LayerId("layer"), ReadCondition(c, schema));
            })]
            : [];
        return new Template(r.TemplateId("id"), r.String("name"), size, r.AnyLength("bleed"), r.AnyLength("safeMargin"), layers, [.. rules], bindings, showWhen)
        {
            Reminders = !r.Has("reminders") || r.Bool("reminders"),
            Guides = r.Has("guides")
                ? [.. r.Array("guides").Select((node, i) =>
                {
                    var g = r.Object(node, $"guides[{i}]");
                    var axis = g.String("axis") switch
                    {
                        "vertical" => GuideAxis.Vertical,
                        "horizontal" => GuideAxis.Horizontal,
                        var other => throw g.Fail($"A guide runs \"{other}\"; it should be \"vertical\" or \"horizontal\"."),
                    };
                    return new Guide(axis, g.AnyLength("at"));
                })]
                : [],
            Back = r.Has("back") ? r.TemplateId("back") : null,
            Looks = r.Has("looks") ? LookJson.ReadLooks(r) : [],
        };
    }

    /// <summary>A set's template and template rules from its entry in project.json.</summary>
    public static (TemplateId? Template, ValueList<TemplateRule> Rules) ReadSetTemplates(Reader set, Schema schema)
    {
        TemplateId? template = set.Has("template") ? set.TemplateId("template") : null;
        if (!set.Has("templateRules"))
        {
            return (template, []);
        }

        var rules = set.Array("templateRules").Select((node, i) =>
        {
            var rule = set.Object(node, $"templateRules[{i}]");
            return new TemplateRule(ReadCondition(rule, schema), rule.TemplateId("template"));
        });
        return (template, [.. rules]);
    }

    private static ValueList<Layer> ReadLayers(Reader r, JsonArray array, string where) =>
        [.. array.Select((node, i) => ReadLayer(r.Object(node, $"{where}[{i}]")))];

    private static Layer ReadLayer(Reader r)
    {
        var id = r.LayerId("id");
        var name = r.String("name");
        var transform = new Transform(
            r.AnyLength("x"), r.AnyLength("y"),
            r.Has("rotation") ? r.Double("rotation") : 0,
            r.Has("scaleX") ? r.Double("scaleX") : 1,
            r.Has("scaleY") ? r.Double("scaleY") : 1);
        var opacity = r.Double("opacity");
        var visible = r.Bool("visible");
        var locked = r.Bool("locked");

        Layer layer = r.String("type") switch
        {
            "group" => new GroupLayer(id, name, transform, opacity, visible, locked, ReadLayers(r, r.Array("layers"), "layers"), r.Bool("clips"),
                r.Has("folder") && r.Bool("folder")),
            "rectangle" => new RectangleLayer(id, name, transform, opacity, visible, locked, Fill(r), Stroke(r),
                r.AnyLength("width"), r.AnyLength("height"), r.AnyLength("cornerRadius")),
            "ellipse" => new EllipseLayer(id, name, transform, opacity, visible, locked, Fill(r), Stroke(r), r.AnyLength("width"), r.AnyLength("height")),
            "path" => new PathLayer(id, name, transform, opacity, visible, locked, Fill(r), Stroke(r),
                PathText.Parse(r.String("path"), r.Name("fillRule", FillRules.Values)) ?? throw r.Fail("\"path\" isn't a readable outline.")) { Mirror = Mirror(r) },
            "image" => new ImageLayer(id, name, transform, opacity, visible, locked, r.String("asset"),
                r.AnyLength("width"), r.AnyLength("height"), r.Name("fit", Fits.Values)) { Scaling = Scaling(r) },
            "artFrame" => new ArtFrameLayer(id, name, transform, opacity, visible, locked, r.AnyLength("width"), r.AnyLength("height"),
                r.Name("fit", Fits.Values), ReadPoint(r, r.Json["offset"], "offset"), r.Double("scale")) { Scaling = Scaling(r) },
            "text" => new TextLayer(id, name, transform, opacity, visible, locked, ReadParagraphs(r), ReadFit(r),
                r.AnyLength("width"), r.AnyLength("height")) { Stroke = Stroke(r) },
            var other => throw r.Fail($"\"type\" is an unknown kind of layer \"{other}\"."),
        };
        return layer with
        {
            Blend = r.Has("blend") ? r.Name("blend", Blends.Values) : LayerBlend.Normal,
            Finish = r.Has("finish") ? ReadFinish(r) : LayerFinish.None,
            LetsFinishesThrough = r.Has("letsFinishesThrough") && r.Bool("letsFinishesThrough"),
        };
    }

    private static void WriteFinish(Utf8JsonWriter w, LayerFinish finish)
    {
        w.WriteStartArray("finish");
        foreach (var (one, name) in FinishNames)
        {
            if (finish.HasFlag(one))
            {
                w.WriteStringValue(name);
            }
        }

        w.WriteEndArray();
    }

    private static LayerFinish ReadFinish(Reader r) => r.Array("finish").Aggregate(LayerFinish.None, (all, node) =>
        node?.GetValueKind() == JsonValueKind.String && FinishNames.FirstOrDefault(f => f.Name == node.GetValue<string>()) is { Name: not null } known
            ? all | known.Finish
            : throw r.Fail($"\"finish\" holds {node?.ToJsonString() ?? "null"}, which isn't a finish."));

    private static PathMirror? Mirror(Reader r)
    {
        if (!r.Has("mirror"))
        {
            return null;
        }

        var m = r.Object(r.Json["mirror"], "mirror");
        return new PathMirror(m.Has("x") ? m.AnyLength("x") : null, m.Has("y") ? m.AnyLength("y") : null);
    }

    private static PictureScaling Scaling(Reader r) => r.Has("scaling") ? r.Name("scaling", Scalings.Values) : PictureScaling.Smooth;

    private static Paint? Fill(Reader r) => r.Has("fill") ? ReadPaint(r, r.Json["fill"], "fill") : null;

    private static Stroke? Stroke(Reader r)
    {
        if (!r.Has("stroke"))
        {
            return null;
        }

        var s = r.Object(r.Json["stroke"], "stroke");
        ValueList<Length> dashes = s.Has("dashes") ? [.. s.Array("dashes").Select((d, i) => s.LengthValue(d, $"dashes[{i}]"))] : [];
        return new Stroke(ReadPaint(s, s.Json["paint"], "paint"), s.AnyLength("width"), s.Name("join", Joins.Values), s.Name("cap", Caps.Values), dashes);
    }

    private static ValueList<TextParagraph> ReadParagraphs(Reader r)
    {
        ValueList<TextParagraph> paragraphs =
        [
            .. r.Array("paragraphs").Select((node, i) =>
            {
                var p = r.Object(node, $"paragraphs[{i}]");
                return new TextParagraph(ReadContent(p, "content"), ReadStyle(p.Object(p.Json["style"], "style")))
                {
                    Linked = p.Has("paragraphStyle") ? p.ParagraphStyleId("paragraphStyle") : null,
                };
            }),
        ];
        return paragraphs.IsEmpty ? throw r.Fail("\"paragraphs\" is empty: a text frame has at least one.") : paragraphs;
    }

    private static TextFit ReadFit(Reader r)
    {
        if (!r.Has("fit"))
        {
            return TextFit.Default;
        }

        var f = r.Object(r.Json["fit"], "fit");
        return new TextFit(
            f.Has("verticalAlign") ? f.Name("verticalAlign", VerticalAlignments.Values) : VerticalAlignment.Top,
            f.Has("shrinkTo") ? f.Double("shrinkTo") : null);
    }

    internal static ValueList<TextPart> ReadContent(Reader r, string key) =>
    [
        .. r.Array(key).Select<JsonNode?, TextPart>((node, i) => node is JsonObject
            ? new FieldText(r.Object(node, $"{key}[{i}]").FieldId("field"))
            : new LiteralText(r.StringValue(node, $"{key}[{i}]"))),
    ];

    /// <summary>A paragraph's look, as <see cref="WriteStyle"/> writes it.</summary>
    internal static TextStyle ReadStyle(Reader s) => new(
        s.String("font"),
        s.AnyLength("size"),
        ReadColour(s, s.Json["colour"], "colour"),
        s.Name("align", Alignments.Values),
        s.Double("leading"),
        s.Has("weight") ? s.Int("weight") : TextStyle.Regular,
        s.Has("italic") && s.Bool("italic"))
    {
        SpaceBefore = s.Has("spaceBefore") ? s.AnyLength("spaceBefore") : Length.Zero,
        SpaceAfter = s.Has("spaceAfter") ? s.AnyLength("spaceAfter") : Length.Zero,
        Divider = s.Has("divider") ? ReadDivider(s.Object(s.Json["divider"], "divider")) : null,
        RulesText = s.Has("rulesText") && s.Bool("rulesText"),
        SpaceBetween = s.Has("spaceBetween") ? s.AnyLength("spaceBetween") : Length.Zero,
        Bullet = s.Has("bullet") ? s.String("bullet") : TextStyle.DefaultBullet,
        BulletIndent = s.Has("bulletIndent") ? s.AnyLength("bulletIndent") : null,
    };

    private static ParagraphDivider ReadDivider(Reader d) => new(
        ReadColour(d, d.Json["colour"], "colour"),
        d.AnyLength("thickness"),
        d.Has("inset") ? d.AnyLength("inset") : Length.Zero);

    private static Paint ReadPaint(Reader parent, JsonNode? node, string where)
    {
        var p = parent.Object(node, where);
        return p.String("type") switch
        {
            "solid" => new SolidPaint(ReadColour(p, p.Json["colour"], "colour")),
            "linear" => new LinearGradient(ReadPoint(p, p.Json["start"], "start"), ReadPoint(p, p.Json["end"], "end"), ReadStops(p)),
            "radial" => new RadialGradient(ReadPoint(p, p.Json["centre"], "centre"), p.AnyLength("radius"), ReadStops(p)),
            var other => throw p.Fail($"\"{where}\" has an unknown kind of paint \"{other}\"."),
        };
    }

    private static ValueList<GradientStop> ReadStops(Reader p) =>
    [
        .. p.Array("stops").Select((node, i) =>
        {
            var stop = p.Object(node, $"stops[{i}]");
            return new GradientStop(stop.Double("offset"), ReadColour(stop, stop.Json["colour"], "colour"), stop.Double("opacity"))
            {
                Midpoint = stop.Has("midpoint") ? stop.Double("midpoint") : GradientStop.EvenMidpoint,
            };
        }),
    ];

    public static Colour ReadColour(Reader parent, JsonNode? node, string where)
    {
        var c = parent.Object(node, where);
        if (c.Has("rgb"))
        {
            var space = c.Has("space") ? c.Name("space", Spaces.Values) : RgbSpace.Srgb;
            return RgbColour.TryFromHex(c.String("rgb"), space, out var rgb) ? rgb : throw c.Fail($"\"{where}\" should be a colour like \"#FF8800\".");
        }

        if (c.Has("swatch"))
        {
            return new SwatchColour(c.SwatchId("swatch"));
        }

        var inks = c.Json["cmyk"] as JsonArray;
        if (inks is not { Count: 4 })
        {
            throw c.Fail($"\"{where}\" should have \"rgb\", four \"cmyk\" inks or a \"swatch\".");
        }

        return new CmykColour(c.DecimalValue(inks[0], "cmyk"), c.DecimalValue(inks[1], "cmyk"), c.DecimalValue(inks[2], "cmyk"), c.DecimalValue(inks[3], "cmyk"));
    }

    internal static LengthPoint ReadPoint(Reader r, JsonNode? node, string where) =>
        node is JsonArray { Count: 2 } xy
            ? new LengthPoint(r.LengthValue(xy[0], where), r.LengthValue(xy[1], where))
            : throw r.Fail($"\"{where}\" should be a point like [\"3mm\", \"4mm\"].");

    internal static Condition ReadCondition(Reader rule, Schema schema) =>
        new([.. rule.Array("when").Select((node, i) =>
        {
            var clause = rule.Object(node, $"when[{i}]");
            var fieldId = clause.FieldId("field");
            var field = schema.Find(fieldId) ?? throw clause.Fail($"A rule looks at field {fieldId}, which isn't in the schema.");
            ValueList<FieldValue> values = clause.Has("values")
                ? [.. clause.Array("values").Select(v => ReadValue(clause, v, field))]
                : [];
            return new Clause(fieldId, clause.Name("test", Tests.Values), values);
        })]);

    // A rule compares with single values: one choice even for a multi-choice field.
    private static FieldValue ReadValue(Reader r, JsonNode? node, FieldDef field) => (field.Type, node?.GetValueKind()) switch
    {
        (FieldType.Choice or FieldType.MultiChoice, JsonValueKind.String) => new ChoiceValue(node!.GetValue<string>()),
        _ => r.Value(node, field),
    };

    private static LayerChange ReadChange(Reader c)
    {
        var layer = c.LayerId("layer");
        if (c.Has("visible"))
        {
            return new ShowLayer(layer, c.Bool("visible"));
        }

        if (c.Has("fill"))
        {
            return new SetFill(layer, c.Json["fill"] is null ? null : ReadPaint(c, c.Json["fill"], "fill"));
        }

        if (c.Has("strokePaint"))
        {
            return new SetStrokePaint(layer, ReadPaint(c, c.Json["strokePaint"], "strokePaint"));
        }

        if (c.Has("textColour"))
        {
            return new SetTextColour(layer, ReadColour(c, c.Json["textColour"], "textColour"));
        }

        if (c.Has("finish"))
        {
            return new SetFinish(layer, ReadFinish(c));
        }

        return c.Has("opacity") ? new SetOpacity(layer, c.Double("opacity")) : throw c.Fail("A rule's change says nothing to change.");
    }

    /// <summary>The project's foil, height, corners and thickness, as the project file holds them (format 20).</summary>
    public static void WriteFinishes(Utf8JsonWriter w, ProjectFinishes finishes)
    {
        w.WriteStartObject("finishes");
        w.WriteString("foil", Foils.Name(finishes.Foil));
        w.WritePropertyName("foilColour");
        WriteColour(w, finishes.FoilColour);
        w.WriteString("pattern", FoilPatterns.Name(finishes.Pattern));
        w.WriteString("height", LengthText.FormatExact(finishes.Height));
        w.WriteString("corners", LengthText.FormatExact(finishes.Corners));
        w.WriteString("thickness", LengthText.FormatExact(finishes.Thickness));
        w.WriteEndObject();
    }

    public static ProjectFinishes ReadFinishes(Reader project)
    {
        var r = project.Object(project.Json["finishes"], "finishes");
        return new ProjectFinishes(
            r.Name("foil", Foils.Values),
            ReadColour(r, r.Json["foilColour"], "foilColour") as RgbColour ?? throw r.Fail("\"foilColour\" should be an RGB colour."),
            r.Name("pattern", FoilPatterns.Values),
            r.AnyLength("height"))
        {
            // Trial builds of format 20 didn't write these yet.
            Corners = r.Has("corners") ? r.AnyLength("corners") : ProjectFinishes.Default.Corners,
            Thickness = r.Has("thickness") ? r.AnyLength("thickness") : ProjectFinishes.Default.Thickness,
        };
    }

    /// <summary>Two-way names for an enum, as the file writes them.</summary>
    private sealed class Names<T>
        where T : struct, Enum
    {
        private readonly FrozenDictionary<T, string> _names;

        public Names((T Value, string Name)[] pairs)
        {
            _names = pairs.ToFrozenDictionary(p => p.Value, p => p.Name);
            Values = pairs.ToFrozenDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
            if (Enum.GetValues<T>().Any(v => !_names.ContainsKey(v)))
            {
                throw new InvalidOperationException($"Every {typeof(T).Name} needs a name in the file format.");
            }
        }

        public FrozenDictionary<string, T> Values { get; }

        public string Name(T value) => _names.TryGetValue(value, out var name) ? name : throw new ArgumentOutOfRangeException(nameof(value), value, null);
    }
}

/// <summary>
/// A path's outline as text: absolute commands M (move), L (line), C (curve) and Z (close), with coordinates in
/// millimetres, e.g. "M0 0 L10 0 C12 0 14 2 14 4 Z". Every figure starts with M.
/// </summary>
public static class PathText
{
    public static string Format(PathGeometry path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var text = new StringBuilder();
        foreach (var figure in path.Figures)
        {
            Command(text, 'M', figure.Start);
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case LineSegment l:
                        Command(text, 'L', l.To);
                        break;
                    case CubicSegment c:
                        Command(text, 'C', c.Control1, c.Control2, c.To);
                        break;
                    default:
                        throw new NotSupportedException($"No file format for {segment.GetType().Name}.");
                }
            }

            if (figure.Closed)
            {
                text.Append(text.Length > 0 ? " Z" : "Z");
            }
        }

        return text.ToString();
    }

    /// <summary>The outline in <paramref name="text"/>, or null when it isn't one.</summary>
    public static PathGeometry? Parse(string text, FillRule fillRule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var figures = new List<PathFigure>();
        LengthPoint? start = null;
        var segments = new List<PathSegment>();
        var closed = false;

        void EndFigure()
        {
            if (start is { } s)
            {
                figures.Add(new PathFigure(s, [.. segments], closed));
            }

            segments.Clear();
            closed = false;
        }

        var i = 0;
        while (i < tokens.Length)
        {
            var command = tokens[i];
            if (command == "Z")
            {
                if (start is null || closed)
                {
                    return null;
                }

                closed = true;
                i++;
                continue;
            }

            if (command.Length < 2 || !TryPoints(tokens, ref i, command[0] == 'C' ? 3 : 1, out var points))
            {
                return null;
            }

            switch (command[0])
            {
                case 'M':
                    EndFigure();
                    start = points[0];
                    break;
                case 'L' when start is not null && !closed:
                    segments.Add(new LineSegment(points[0]));
                    break;
                case 'C' when start is not null && !closed:
                    segments.Add(new CubicSegment(points[0], points[1], points[2]));
                    break;
                default:
                    return null;
            }
        }

        EndFigure();
        return new PathGeometry([.. figures], fillRule);
    }

    // Reads `count` points. The first number is glued to its command letter ("M12.5"), the rest stand alone.
    private static bool TryPoints(string[] tokens, ref int i, int count, out LengthPoint[] points)
    {
        points = new LengthPoint[count];
        var numbers = new List<string> { tokens[i][1..] };
        for (var n = 1; n < count * 2; n++)
        {
            if (i + n >= tokens.Length)
            {
                return false;
            }

            numbers.Add(tokens[i + n]);
        }

        for (var p = 0; p < count; p++)
        {
            if (!TryMm(numbers[2 * p], out var x) || !TryMm(numbers[(2 * p) + 1], out var y))
            {
                return false;
            }

            points[p] = new LengthPoint(x, y);
        }

        i += count * 2;
        return true;
    }

    private static bool TryMm(string text, out Length length)
    {
        length = Length.Zero;
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mm))
        {
            return false;
        }

        try
        {
            length = Length.Millimetre(mm);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static void Command(StringBuilder text, char letter, params ReadOnlySpan<LengthPoint> points)
    {
        if (text.Length > 0)
        {
            text.Append(' ');
        }

        text.Append(letter);
        for (var i = 0; i < points.Length; i++)
        {
            if (i > 0)
            {
                text.Append(' ');
            }

            text.Append(Mm(points[i].X)).Append(' ').Append(Mm(points[i].Y));
        }
    }

    private static string Mm(Length length) =>
        decimal.Round(length.In(LengthUnit.Millimetre), 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture);
}
