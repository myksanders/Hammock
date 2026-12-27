using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Layouts;

/// <summary>What a template uses of its project, to take along in a layout.</summary>
public static class LayoutUses
{
    /// <summary>Every field the template reads: in text, bindings, conditions, rules and looks.</summary>
    public static IEnumerable<FieldId> Fields(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.AllLayers().OfType<TextLayer>().SelectMany(t => t.Parts).OfType<FieldText>().Select(f => f.Field)
            .Concat(template.Bindings.Select(b => b.Field))
            .Concat(template.ShowConditions.SelectMany(c => c.When.Fields))
            .Concat(template.Rules.SelectMany(r => r.When.Fields))
            .Concat(template.Looks.SelectMany(l => l.Graph.AllNodes()).SelectMany(n => n.Settings).Select(s => s.Value).OfType<FieldSetting>().Select(f => f.Field))
            .Distinct();
    }

    /// <summary>The project's pictures the template shows, in layers and in looks, by the names templates give them.</summary>
    public static IEnumerable<string> Pictures(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.AllLayers().OfType<ImageLayer>().Select(i => i.Asset).Concat(template.Looks.SelectMany(l => l.Graph.Assets())).Distinct(StringComparer.Ordinal);
    }

    /// <summary>The font families the template's text is set in.</summary>
    public static IEnumerable<string> FontFamilies(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Paragraphs().Select(p => p.Style.FontFamily).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    internal static bool IsColour(BoundProperty property) => property is BoundProperty.Fill or BoundProperty.StrokeColour or BoundProperty.TextColour;

    internal static IEnumerable<Colour> Colours(ParagraphStyle style) =>
        style.Style.Divider is { } d ? [style.Style.Colour, d.Colour] : [style.Style.Colour];
}
