namespace Hammock.Model.Templates;

/// <summary>Every paragraph of a template's text frames, to find, check and change them together.</summary>
public static class TemplateParagraphs
{
    /// <summary>Every paragraph in the template, groups and folders included.</summary>
    public static IEnumerable<TextParagraph> Paragraphs(this Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.AllLayers().OfType<TextLayer>().SelectMany(t => t.Paragraphs);
    }

    /// <summary>The template with each paragraph replaced by <paramref name="map"/>'s answer. Unchanged parts stay the same objects.</summary>
    public static Template MapParagraphs(this Template template, Func<TextParagraph, TextParagraph> map)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(map);
        var layers = MapLayers(template.Layers, map);
        return layers == template.Layers ? template : template with { Layers = layers };
    }

    private static ValueList<Layer> MapLayers(ValueList<Layer> layers, Func<TextParagraph, TextParagraph> map)
    {
        var mapped = layers.Select(l => Map(l, map)).ToList();
        return mapped.Select((l, i) => ReferenceEquals(l, layers[i])).All(same => same) ? layers : [.. mapped];
    }

    private static Layer Map(Layer layer, Func<TextParagraph, TextParagraph> map)
    {
        switch (layer)
        {
            case GroupLayer g:
                var children = MapLayers(g.Layers, map);
                return children == g.Layers ? g : g with { Layers = children };
            case TextLayer t:
                var paragraphs = t.Paragraphs.Select(map).ToList();
                return paragraphs.Select((p, i) => ReferenceEquals(p, t.Paragraphs[i])).All(same => same)
                    ? t
                    : t with { Paragraphs = [.. paragraphs] };
            default:
                return layer;
        }
    }
}
