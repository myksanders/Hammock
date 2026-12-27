using System.Buffers;
using System.Text.Json;
using Hammock.Model;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>Turns a project into the bytes of its files. Pure: the same project always gives the same bytes.</summary>
public static class ProjectWriter
{
    /// <summary>Every file of the project.</summary>
    public static SortedDictionary<string, byte[]> AllFiles(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [ProjectFormat.ProjectFile] = ProjectFile(project),
            [ProjectFormat.SchemaFile] = SchemaFile(project.Schema),
        };
        foreach (var card in project.Cards.Values)
        {
            files[ProjectFormat.CardFile(card.Id)] = CardFile(card);
        }

        foreach (var template in project.Templates.Values)
        {
            files[ProjectFormat.TemplateFile(template.Id)] = TemplateFile(template);
        }

        return files;
    }

    /// <summary>
    /// Only the files that differ between two versions: files to write, and card and template files to delete.
    /// Cheap, because unchanged cards and templates are the very same objects in both versions.
    /// </summary>
    public static (SortedDictionary<string, byte[]> Writes, List<string> Deletes) Differences(Project before, Project after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var writes = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var deletes = new List<string>();

        // project.json is small, so its bytes are compared: nothing it holds (name, sets, swatches, art) can be missed.
        if (!ReferenceEquals(before, after))
        {
            var project = ProjectFile(after);
            if (!project.AsSpan().SequenceEqual(ProjectFile(before)))
            {
                writes[ProjectFormat.ProjectFile] = project;
            }
        }

        if (!before.Schema.Equals(after.Schema))
        {
            writes[ProjectFormat.SchemaFile] = SchemaFile(after.Schema);
        }

        if (!ReferenceEquals(before.Cards, after.Cards))
        {
            foreach (var card in after.Cards.Values)
            {
                if (!before.Cards.TryGetValue(card.Id, out var old) || (!ReferenceEquals(old, card) && !old.Equals(card)))
                {
                    writes[ProjectFormat.CardFile(card.Id)] = CardFile(card);
                }
            }

            deletes.AddRange(before.Cards.Keys.Where(id => !after.Cards.ContainsKey(id)).Select(ProjectFormat.CardFile));
        }

        if (!ReferenceEquals(before.Templates, after.Templates))
        {
            foreach (var template in after.Templates.Values)
            {
                if (!before.Templates.TryGetValue(template.Id, out var old) || (!ReferenceEquals(old, template) && !old.Equals(template)))
                {
                    writes[ProjectFormat.TemplateFile(template.Id)] = TemplateFile(template);
                }
            }

            deletes.AddRange(before.Templates.Keys.Where(id => !after.Templates.ContainsKey(id)).Select(ProjectFormat.TemplateFile));
        }

        return (writes, deletes);
    }

    public static byte[] ProjectFile(Project project) => Write(w =>
    {
        ArgumentNullException.ThrowIfNull(project);
        w.WriteNumber("format", ProjectFormat.CurrentVersion);
        w.WriteString("name", project.Name);
        w.WriteStartArray("sets");
        foreach (var set in project.Sets)
        {
            w.WriteStartObject();
            w.WriteString("id", set.Id.ToString());
            w.WriteString("name", set.Name);
            w.WriteString("cardWidth", LengthText.FormatExact(set.CardSize.Width));
            w.WriteString("cardHeight", LengthText.FormatExact(set.CardSize.Height));
            TemplateJson.WriteSetTemplates(w, set);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        if (!project.Swatches.IsEmpty)
        {
            w.WriteStartArray("swatches");
            foreach (var swatch in project.Swatches)
            {
                w.WriteStartObject();
                w.WriteString("id", swatch.Id.ToString());
                w.WriteString("name", swatch.Name);
                w.WritePropertyName("colour");
                TemplateJson.WriteColour(w, swatch.Colour);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (!project.ParagraphStyles.IsEmpty)
        {
            w.WriteStartArray("paragraphStyles");
            foreach (var style in project.ParagraphStyles)
            {
                w.WriteStartObject();
                w.WriteString("id", style.Id.ToString());
                w.WriteString("name", style.Name);
                w.WritePropertyName("style");
                TemplateJson.WriteStyle(w, style.Style);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (!project.Symbols.IsEmpty)
        {
            w.WriteStartArray("symbols");
            foreach (var symbol in project.Symbols)
            {
                TemplateJson.WriteSymbol(w, symbol);
            }

            w.WriteEndArray();
        }

        if (!project.Keywords.IsEmpty)
        {
            w.WriteStartArray("keywords");
            foreach (var keyword in project.Keywords)
            {
                TemplateJson.WriteKeyword(w, keyword);
            }

            w.WriteEndArray();
        }

        // Left out while it is the italic every project starts with.
        if (!project.ReminderStyle.Equals(Model.Templates.CharacterStyle.ItalicText))
        {
            w.WritePropertyName("reminderStyle");
            TemplateJson.WriteCharacterStyle(w, project.ReminderStyle);
        }

        if (!project.TextRules.IsEmpty)
        {
            w.WriteStartArray("textRules");
            foreach (var rule in project.TextRules)
            {
                TemplateJson.WriteTextRule(w, rule);
            }

            w.WriteEndArray();
        }

        ArtJson.WriteSource(w, project.Art);
        if (!project.PrintSetups.IsEmpty)
        {
            w.WriteStartArray("printSetups");
            foreach (var setup in project.PrintSetups)
            {
                PrintSetupJson.Write(w, setup);
            }

            w.WriteEndArray();
        }

        // Left out while it is the light every project starts with.
        if (project.Light != Model.Templates.GlobalLight.Default)
        {
            w.WriteStartObject("light");
            w.WriteNumber("angle", project.Light.Angle);
            w.WriteNumber("altitude", project.Light.Altitude);
            w.WriteEndObject();
        }

        // Left out while it is the foil every project starts with.
        if (project.Finishes != Model.Templates.ProjectFinishes.Default)
        {
            TemplateJson.WriteFinishes(w, project.Finishes);
        }
    });

    public static byte[] SchemaFile(Schema schema) => Write(w =>
    {
        ArgumentNullException.ThrowIfNull(schema);
        w.WriteNumber("format", ProjectFormat.CurrentVersion);
        w.WriteStartArray("fields");
        foreach (var field in schema.Fields)
        {
            w.WriteStartObject();
            w.WriteString("id", field.Id.ToString());
            w.WriteString("name", field.Name);
            w.WriteString("type", TypeName(field.Type));
            if (field.HasChoices)
            {
                w.WriteStartArray("choices");
                foreach (var choice in field.Choices)
                {
                    w.WriteStringValue(choice);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    });

    public static byte[] CardFile(Card card) => Write(w =>
    {
        ArgumentNullException.ThrowIfNull(card);
        w.WriteNumber("format", ProjectFormat.CurrentVersion);
        w.WriteString("id", card.Id.ToString());
        w.WriteString("set", card.Set.ToString());
        w.WriteStartObject("values");

        // Sorted by field ID, not schema order, so reordering fields doesn't rewrite every card file.
        foreach (var (field, value) in card.Values.OrderBy(kv => kv.Key))
        {
            w.WritePropertyName(field.ToString());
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
                case MultiChoiceValue m:
                    w.WriteStartArray();
                    foreach (var choice in m.Choices)
                    {
                        w.WriteStringValue(choice);
                    }

                    w.WriteEndArray();
                    break;
                case YesNoValue y:
                    w.WriteBooleanValue(y.Value);
                    break;
                default:
                    throw new NotSupportedException($"No file format for {value.GetType().Name}.");
            }
        }

        w.WriteEndObject();
        ArtJson.WriteCard(w, card.Art);
    });

    public static byte[] TemplateFile(Model.Templates.Template template) => Write(w =>
    {
        ArgumentNullException.ThrowIfNull(template);
        w.WriteNumber("format", ProjectFormat.CurrentVersion);
        TemplateJson.WriteTemplate(w, template);
    });

    internal static string TypeName(FieldType type) => type switch
    {
        FieldType.Text => "text",
        FieldType.MultilineText => "multilineText",
        FieldType.Number => "number",
        FieldType.Choice => "choice",
        FieldType.MultiChoice => "multiChoice",
        FieldType.YesNo => "yesNo",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    private static byte[] Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, ProjectFormat.WriterOptions))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }
}
