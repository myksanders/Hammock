using System.Text.Json;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>
/// How layers' looks are written in template files (format 14, ADR 0044):
/// <code>
/// "looks": [{ "layer": id, "nodes": [...], "links": [...] }]
/// node:  { "id", "kind", "at": [x, y], "label"?, "muted"?, "settings"?: [{ "name", one of "number" | "length" |
///          "colour" | "yesNo" | "text" | "field" | "choice" | "colours": [{ "at", "colour" }] | "asset" }], "group"?: { "ports": [...], "nodes", "links" } }
/// link:  { "from", "output", "to", "input" }
/// port:  { "name", "type", "direction" }
/// </code>
/// A node's kind is kept as written, whether or not this Hammock knows it, so a newer Hammock's nodes survive a save.
/// </summary>
internal static class LookJson
{
    private static readonly Dictionary<string, PortType> Types = new()
    {
        ["picture"] = PortType.Picture,
        ["shape"] = PortType.Shape,
        ["number"] = PortType.Number,
        ["length"] = PortType.Length,
        ["colour"] = PortType.Colour,
        ["yesNo"] = PortType.YesNo,
        ["text"] = PortType.Text,
        ["points"] = PortType.Points,
        ["colours"] = PortType.Colours,
    };

    private static readonly Dictionary<string, PortDirection> Directions = new()
    {
        ["input"] = PortDirection.Input,
        ["output"] = PortDirection.Output,
    };

    public static void WriteLooks(Utf8JsonWriter w, ValueList<LayerLook> looks)
    {
        w.WriteStartArray("looks");
        foreach (var look in looks)
        {
            w.WriteStartObject();
            w.WriteString("layer", look.Layer.ToString());
            WriteGraphBody(w, look.Graph);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    public static ValueList<LayerLook> ReadLooks(Reader r) =>
        [.. r.Array("looks").Select((node, i) =>
        {
            var look = r.Object(node, $"looks[{i}]");
            return new LayerLook(look.LayerId("layer"), ReadGraph(look));
        })];

    internal static void WriteGraphBody(Utf8JsonWriter w, LookGraph graph)
    {
        if (!graph.Ports.IsEmpty)
        {
            w.WriteStartArray("ports");
            foreach (var port in graph.Ports)
            {
                w.WriteStartObject();
                w.WriteString("name", port.Name);
                w.WriteString("type", Types.Single(t => t.Value == port.Type).Key);
                w.WriteString("direction", Directions.Single(d => d.Value == port.Direction).Key);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteStartArray("nodes");
        foreach (var node in graph.Nodes)
        {
            WriteNode(w, node);
        }

        w.WriteEndArray();
        w.WriteStartArray("links");
        foreach (var link in graph.Links)
        {
            w.WriteStartObject();
            w.WriteString("from", link.From.ToString());
            w.WriteString("output", link.Output);
            w.WriteString("to", link.To.ToString());
            w.WriteString("input", link.Input);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteNode(Utf8JsonWriter w, LookNode node)
    {
        w.WriteStartObject();
        w.WriteString("id", node.Id.ToString());
        w.WriteString("kind", node.Kind);
        w.WriteStartArray("at");
        w.WriteNumberValue(node.Position.X);
        w.WriteNumberValue(node.Position.Y);
        w.WriteEndArray();
        if (node.Label is { } label)
        {
            w.WriteString("label", label);
        }

        if (node.Muted)
        {
            w.WriteBoolean("muted", true);
        }

        WriteSettings(w, node.Settings);
        if (node.Inner is { } inner)
        {
            w.WriteStartObject("group");
            WriteGraphBody(w, inner);
            w.WriteEndObject();
        }

        w.WriteEndObject();
    }

    /// <summary>Writes <c>"settings": [...]</c>, or nothing when there are none.</summary>
    internal static void WriteSettings(Utf8JsonWriter w, ValueList<NodeSetting> settings)
    {
        if (settings.IsEmpty)
        {
            return;
        }

        w.WriteStartArray("settings");
        foreach (var setting in settings)
        {
            w.WriteStartObject();
            w.WriteString("name", setting.Name);
            WriteValue(w, setting.Value);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>Reads <c>"settings"</c>, or none when it isn't there.</summary>
    internal static ValueList<NodeSetting> ReadSettings(Reader r) =>
        r.Has("settings")
            ? [.. r.Array("settings").Select((n, i) =>
            {
                var s = r.Object(n, $"settings[{i}]");
                return new NodeSetting(s.String("name"), ReadValue(s));
            })]
            : [];

    private static void WriteValue(Utf8JsonWriter w, LookValue value)
    {
        switch (value)
        {
            case NumberSetting n:
                w.WriteNumber("number", n.Number);
                break;
            case LengthSetting l:
                w.WriteString("length", LengthText.FormatExact(l.Length));
                break;
            case ColourSetting c:
                w.WritePropertyName("colour");
                TemplateJson.WriteColour(w, c.Colour);
                break;
            case YesNoSetting b:
                w.WriteBoolean("yesNo", b.Value);
                break;
            case TextSetting t:
                w.WriteString("text", t.Text);
                break;
            case FieldSetting f:
                w.WriteString("field", f.Field.ToString());
                break;
            case ChoiceSetting c:
                w.WriteString("choice", c.Choice);
                break;
            case ColoursSetting row:
                w.WriteStartArray("colours");
                foreach (var colour in row.Row)
                {
                    w.WriteStartObject();
                    w.WriteNumber("at", colour.Place);
                    w.WritePropertyName("colour");
                    TemplateJson.WriteColour(w, colour.Colour);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case AssetSetting a:
                w.WriteString("asset", a.Asset);
                break;
            default:
                throw new NotSupportedException($"No file format for {value.GetType().Name}.");
        }
    }

    internal static LookGraph ReadGraph(Reader r)
    {
        var nodes = r.Array("nodes").Select((n, i) => ReadNode(r.Object(n, $"nodes[{i}]"))).ToList();
        var links = r.Array("links").Select((n, i) =>
        {
            var l = r.Object(n, $"links[{i}]");
            return new LookLink(l.NodeId("from"), l.String("output"), l.NodeId("to"), l.String("input"));
        });
        var ports = r.Has("ports")
            ? r.Array("ports").Select((n, i) =>
            {
                var p = r.Object(n, $"ports[{i}]");
                return new GroupPort(p.String("name"), p.Name("type", Types), p.Name("direction", Directions));
            })
            : [];
        return new LookGraph([.. nodes], [.. links]) { Ports = [.. ports] };
    }

    private static LookNode ReadNode(Reader r)
    {
        var at = r.Array("at");
        if (at.Count != 2)
        {
            throw r.Fail("A node's \"at\" should be [x, y].");
        }

        return new LookNode(r.NodeId("id"), r.String("kind"), new PanelPoint(r.DecimalValue(at[0], "at"), r.DecimalValue(at[1], "at")), ReadSettings(r))
        {
            Label = r.Has("label") ? r.String("label") : null,
            Muted = r.Has("muted") && r.Bool("muted"),
            Inner = r.Has("group") ? ReadGraph(r.Object(r.Json["group"], "group")) : null,
        };
    }

    private static LookValue ReadValue(Reader s) =>
        s.Has("number") ? new NumberSetting(s.DecimalValue(s.Json["number"], "number"))
        : s.Has("length") ? new LengthSetting(s.AnyLength("length"))
        : s.Has("colour") ? new ColourSetting(TemplateJson.ReadColour(s, s.Json["colour"], "colour"))
        : s.Has("yesNo") ? new YesNoSetting(s.Bool("yesNo"))
        : s.Has("text") ? new TextSetting(s.String("text"))
        : s.Has("field") ? new FieldSetting(s.FieldId("field"))
        : s.Has("choice") ? new ChoiceSetting(s.String("choice"))
        : s.Has("colours") ? new ColoursSetting(
        [
            .. s.Array("colours").Select((node, i) =>
            {
                var c = s.Object(node, $"colours[{i}]");
                return new PlacedColour(c.Double("at"), TemplateJson.ReadColour(c, c.Json["colour"], "colour"));
            }),
        ])
        : s.Has("asset") ? new AssetSetting(s.String("asset"))
        : throw s.Fail("A node's setting should have a value: \"number\", \"length\", \"colour\", \"yesNo\", \"text\", \"field\", \"choice\", \"colours\" or \"asset\".");
}
