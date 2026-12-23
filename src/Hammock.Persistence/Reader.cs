using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hammock.Model;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>Typed access to one JSON object of a project file, with errors that say which file and which key.</summary>
internal sealed record Reader(string Path, JsonObject Json)
{
    public ProjectLoadException Fail(string detail) => new(LoadProblem.Corrupt, Path, detail);

    public string String(string key) => StringValue(Json[key], key);

    public string StringValue(JsonNode? node, string where) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : throw Fail($"\"{where}\" should be text.");

    public JsonArray Array(string key) => Json[key] as JsonArray ?? throw Fail($"\"{key}\" should be a list.");

    public Reader Object(JsonNode? node, string where) =>
        node is JsonObject o ? new Reader(Path, o) : throw Fail($"\"{where}\" should be an object.");

    public CardId CardId(string key) => new(Guid(key));

    public SetId SetId(string key) => new(Guid(key));

    public FieldId FieldId(string key) => ParseFieldId(String(key), key);

    public FieldId ParseFieldId(string text, string where) =>
        System.Guid.TryParseExact(text, "N", out var g) ? new(g) : throw Fail($"\"{where}\" has a malformed ID \"{text}\".");

    public Length Length(string key) =>
        LengthText.TryParse(String(key), CultureInfo.InvariantCulture, LengthUnit.Millimetre, out var length) && length > Model.Units.Length.Zero
            ? length
            : throw Fail($"\"{key}\" should be a positive length like \"63mm\".");

    /// <summary>Any length, negative included (a position can be left of the card).</summary>
    public Length AnyLength(string key) => LengthValue(Json[key], key);

    public Length LengthValue(JsonNode? node, string where) =>
        LengthText.TryParse(StringValue(node, where), CultureInfo.InvariantCulture, LengthUnit.Millimetre, out var length)
            ? length
            : throw Fail($"\"{where}\" should be a length like \"3mm\".");

    public bool Has(string key) => Json.ContainsKey(key);

    public bool Bool(string key) =>
        Json[key] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : throw Fail($"\"{key}\" should be true or false.");

    public double Double(string key) => DoubleValue(Json[key], key);

    public int Int(string key) =>
        Json[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<int>(out var i)
            ? i
            : throw Fail($"\"{key}\" should be a whole number.");

    public double DoubleValue(JsonNode? node, string where) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) && double.IsFinite(d)
            ? d
            : throw Fail($"\"{where}\" should be a number.");

    public decimal DecimalValue(JsonNode? node, string where)
    {
        try
        {
            return node is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<decimal>() : throw Fail($"\"{where}\" should be a number.");
        }
        catch (Exception e) when (e is FormatException or OverflowException or InvalidOperationException)
        {
            throw new ProjectLoadException(LoadProblem.Corrupt, Path, $"The number in \"{where}\" is out of range.", e);
        }
    }

    /// <summary>One of the names in <paramref name="names"/>, as the file writes them.</summary>
    public T Name<T>(string key, IReadOnlyDictionary<string, T> names) =>
        names.TryGetValue(String(key), out var value) ? value : throw Fail($"\"{key}\" has an unknown value \"{String(key)}\".");

    public Model.TemplateId TemplateId(string key) => new(Guid(key));

    public Model.LayerId LayerId(string key) => new(Guid(key));

    public Model.NodeId NodeId(string key) => new(Guid(key));

    public Model.SwatchId SwatchId(string key) => new(Guid(key));

    public Model.ParagraphStyleId ParagraphStyleId(string key) => new(Guid(key));

    public Model.SymbolId SymbolId(string key) => new(Guid(key));

    public Model.KeywordId KeywordId(string key) => new(Guid(key));

    public Model.TextRuleId TextRuleId(string key) => new(Guid(key));

    public FieldType FieldType(string key) => String(key) switch
    {
        "text" => Model.FieldType.Text,
        "multilineText" => Model.FieldType.MultilineText,
        "number" => Model.FieldType.Number,
        "choice" => Model.FieldType.Choice,
        "multiChoice" => Model.FieldType.MultiChoice,
        "yesNo" => Model.FieldType.YesNo,
        var other => throw Fail($"\"{key}\" is an unknown field type \"{other}\"."),
    };

    public FieldValue Value(JsonNode? node, FieldDef field)
    {
        var kind = node?.GetValueKind();
        return (field.Type, kind) switch
        {
            (Model.FieldType.Text or Model.FieldType.MultilineText, JsonValueKind.String) => new TextValue(node!.GetValue<string>()),
            (Model.FieldType.Number, JsonValueKind.Number) => new NumberValue(Number(node!, field)),
            (Model.FieldType.Number, JsonValueKind.String) => new PlaceholderValue(node!.GetValue<string>()),
            (Model.FieldType.Choice, JsonValueKind.String) => new ChoiceValue(node!.GetValue<string>()),
            (Model.FieldType.MultiChoice, JsonValueKind.Array) =>
                new MultiChoiceValue([.. node!.AsArray().Select((c, i) => StringValue(c, $"{field.Name}[{i}]"))]),
            (Model.FieldType.YesNo, JsonValueKind.True or JsonValueKind.False) => new YesNoValue(node!.GetValue<bool>()),
            _ => throw Fail($"The value of \"{field.Name}\" doesn't fit a {ProjectWriter.TypeName(field.Type)} field."),
        };
    }

    private decimal Number(JsonNode node, FieldDef field)
    {
        try
        {
            return node.GetValue<decimal>();
        }
        catch (Exception e) when (e is FormatException or OverflowException or InvalidOperationException)
        {
            throw new ProjectLoadException(LoadProblem.Corrupt, Path, $"The number in \"{field.Name}\" is out of range.", e);
        }
    }

    /// <summary>An ID in a list, such as the templates a text rule is for.</summary>
    public Model.TemplateId TemplateIdValue(JsonNode? node, string where) =>
        System.Guid.TryParseExact(StringValue(node, where), "N", out var g) ? new(g) : throw Fail($"\"{where}\" has a malformed ID.");

    private Guid Guid(string key) =>
        System.Guid.TryParseExact(String(key), "N", out var g) ? g : throw Fail($"\"{key}\" has a malformed ID.");
}
