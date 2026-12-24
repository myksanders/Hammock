namespace Hammock.Model.Templates;

/// <summary>
/// Every colour a template uses: in fills, outlines, gradients, text and variant rules. Swatches use this to
/// find where they are used, to be checked, and to be resolved when a card is drawn.
/// </summary>
public static class TemplateColours
{
    /// <summary>Every colour in the template, including the ones its rules apply.</summary>
    public static IEnumerable<Colour> Colours(this Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var found = new List<Colour>();
        template.MapColours(c =>
        {
            found.Add(c);
            return c;
        });
        return found;
    }

    /// <summary>The template with each colour replaced by <paramref name="map"/>'s answer. Unchanged parts stay the same objects.</summary>
    public static Template MapColours(this Template template, Func<Colour, Colour> map)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(map);
        var layers = MapList(template.Layers, l => Map(l, map));
        var rules = MapList(template.Rules, r => Keep(r, r with { Changes = MapList(r.Changes, c => Map(c, map)) }));
        var looks = MapList(template.Looks, l => l.Graph.MapSettings(v => v is ColourSetting c && map(c.Colour) is var m && !ReferenceEquals(m, c.Colour) ? new ColourSetting(m) : v) is var g && !ReferenceEquals(g, l.Graph) ? l with { Graph = g } : l);
        return Same(layers, template.Layers) && Same(rules, template.Rules) && Same(looks, template.Looks)
            ? template
            : template with { Layers = layers, Rules = rules, Looks = looks };
    }

    public static Layer Map(Layer layer, Func<Colour, Colour> map) => layer switch
    {
        GroupLayer g => Keep(g, g with { Layers = MapList(g.Layers, l => Map(l, map)) }),
        RectangleLayer r => Keep(r, r with { Fill = Map(r.Fill, map), Stroke = Map(r.Stroke, map) }),
        EllipseLayer e => Keep(e, e with { Fill = Map(e.Fill, map), Stroke = Map(e.Stroke, map) }),
        PathLayer p => Keep(p, p with { Fill = Map(p.Fill, map), Stroke = Map(p.Stroke, map) }),
        TextLayer t => Keep(t, t with { Paragraphs = MapList(t.Paragraphs, p => Keep(p, p with { Style = Map(p.Style, map) })), Stroke = Map(t.Stroke, map) }),
        _ => layer,
    };

    /// <summary>A paragraph look with its text and divider colours mapped.</summary>
    public static TextStyle Map(TextStyle style, Func<Colour, Colour> map)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(map);
        var colour = map(style.Colour);
        var divider = style.Divider is { } d ? Keep(d, d with { Colour = map(d.Colour) }) : null;
        return Equals(colour, style.Colour) && ReferenceEquals(divider, style.Divider)
            ? style
            : style with { Colour = colour, Divider = divider };
    }

    public static Paint? Map(Paint? paint, Func<Colour, Colour> map) => paint switch
    {
        null => null,
        SolidPaint s => Keep(s, new SolidPaint(map(s.Colour))),
        LinearGradient l => Keep(l, l with { Stops = Map(l.Stops, map) }),
        RadialGradient r => Keep(r, r with { Stops = Map(r.Stops, map) }),
        _ => paint,
    };

    public static Stroke? Map(Stroke? stroke, Func<Colour, Colour> map) =>
        stroke is null ? null : Keep(stroke, stroke with { Paint = Map(stroke.Paint, map)! });

    private static LayerChange Map(LayerChange change, Func<Colour, Colour> map) => change switch
    {
        SetFill f => Keep(f, f with { Fill = Map(f.Fill, map) }),
        SetStrokePaint s => Keep(s, s with { Paint = Map(s.Paint, map)! }),
        SetTextColour t => Keep(t, t with { Colour = map(t.Colour) }),
        _ => change,
    };

    private static ValueList<GradientStop> Map(ValueList<GradientStop> stops, Func<Colour, Colour> map) =>
        MapList(stops, s => Keep(s, s with { Colour = map(s.Colour) }));

    private static bool Same<T>(ValueList<T> a, ValueList<T> b) where T : class =>
        a.Count == b.Count && a.Zip(b).All(p => ReferenceEquals(p.First, p.Second));

    // The original when nothing inside changed, so unchanged templates stay the very same objects.
    private static T Keep<T>(T before, T after) where T : class => before.Equals(after) ? before : after;

    private static ValueList<T> MapList<T>(ValueList<T> list, Func<T, T> map) where T : class
    {
        var mapped = list.Select(map).ToList();
        return mapped.Zip(list).All(p => ReferenceEquals(p.First, p.Second)) ? list : new ValueList<T>(mapped);
    }
}
