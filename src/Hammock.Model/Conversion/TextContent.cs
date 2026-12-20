using System.Text;
using Hammock.Model.Templates;

namespace Hammock.Model.Conversion;

/// <summary>Why a text frame's words couldn't be read; <see cref="Field"/> names the field that doesn't exist.</summary>
public enum TextContentProblem
{
    None,
    UnknownField,
    Unclosed,
}

/// <summary>What reading a text frame's words gave: its parts, or the problem and the field it concerns.</summary>
public sealed record TextContentReading(ValueList<TextPart> Parts, TextContentProblem Problem = TextContentProblem.None, string? Field = null)
{
    public bool Succeeded => Problem == TextContentProblem.None;
}

/// <summary>
/// A text frame's words as the designer types them: fixed words, with a card's field in braces, e.g.
/// "Cost: {Cost}". Two braces stand for one ("{{" types a "{"). Field names are matched as the schema matches them
/// (ignoring case and surrounding spaces), so a frame keeps its field when the field is renamed.
/// </summary>
public static class TextContent
{
    public static string Format(IEnumerable<TextPart> parts, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(schema);
        var text = new StringBuilder();
        foreach (var part in parts)
        {
            switch (part)
            {
                case LiteralText l:
                    text.Append(l.Text.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));
                    break;
                case FieldText f:
                    var name = schema.Find(f.Field)?.Name ?? "?";
                    text.Append('{').Append(name.Replace("}", "}}", StringComparison.Ordinal)).Append('}');
                    break;
            }
        }

        return text.ToString();
    }

    public static TextContentReading Parse(string text, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(schema);
        var parts = new List<TextPart>();
        var literal = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '{' && At(text, i + 1, '{'))
            {
                literal.Append('{');
                i += 2;
            }
            else if (c == '}')
            {
                // "}}" is one; a lone "}" is taken as it is.
                literal.Append('}');
                i += At(text, i + 1, '}') ? 2 : 1;
            }
            else if (c == '{')
            {
                var (name, end) = FieldName(text, i + 1);
                if (end < 0)
                {
                    return new([], TextContentProblem.Unclosed);
                }

                if (schema.FindByName(name) is not { } field)
                {
                    return new([], TextContentProblem.UnknownField, name.Trim());
                }

                Flush(parts, literal);
                parts.Add(new FieldText(field.Id));
                i = end;
            }
            else
            {
                literal.Append(c);
                i++;
            }
        }

        Flush(parts, literal);
        return new([.. parts]);
    }

    private static bool At(string text, int i, char c) => i < text.Length && text[i] == c;

    // The name from just after "{" to the closing "}" ("}}" inside it is a "}"), and where reading goes on; -1 when it never closes.
    private static (string Name, int End) FieldName(string text, int start)
    {
        var name = new StringBuilder();
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] != '}')
            {
                name.Append(text[i]);
            }
            else if (At(text, i + 1, '}'))
            {
                name.Append('}');
                i++;
            }
            else
            {
                return (name.ToString(), i + 1);
            }
        }

        return ("", -1);
    }

    private static void Flush(List<TextPart> parts, StringBuilder literal)
    {
        if (literal.Length > 0)
        {
            parts.Add(new LiteralText(literal.ToString()));
            literal.Clear();
        }
    }
}
