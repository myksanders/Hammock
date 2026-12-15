using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hammock.Spikes.DocumentModel;

/// <summary>
/// A content hash of a whole project, independent of object identity: two projects with the same
/// content get the same fingerprint. Used to prove undo restores content exactly, not just references.
/// </summary>
public static class Fingerprint
{
    public static string Of(Project p)
    {
        var sb = new StringBuilder();
        sb.Append("P|").Append(p.Name).Append('\n');
        foreach (var f in p.Schema.Fields)
        {
            sb.Append("F|").Append(f.Id.Value).Append('|').Append(f.Name).Append('|').Append(f.Type).Append('|').AppendJoin(',', f.Choices).Append('\n');
        }

        foreach (var (id, card) in p.Cards)
        {
            sb.Append("C|").Append(id.Value).Append('|').Append(card.SetId);
            foreach (var (field, value) in card.Values.OrderBy(kv => kv.Key.Value, StringComparer.Ordinal))
            {
                sb.Append('|').Append(field.Value).Append('=').Append(value switch
                {
                    TextValue t => "t:" + t.Text,
                    NumberValue n => "n:" + n.Number.ToString(CultureInfo.InvariantCulture),
                    ChoiceValue c => "c:" + c.Choice,
                    _ => "?",
                });
            }

            sb.Append('\n');
        }

        foreach (var (id, template) in p.Templates)
        {
            sb.Append("T|").Append(id).Append('|').Append(template.Name).Append('\n');
            AppendLayer(sb, template.Root, 1);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    private static void AppendLayer(StringBuilder sb, Layer l, int depth)
    {
        sb.Append(' ', depth).Append(CultureInfo.InvariantCulture, $"L|{l.Id.Value}|{l.Name}|{l.Kind}|{l.X}|{l.Y}|{l.Width}|{l.Height}|{l.Visible}\n");
        foreach (var c in l.Children)
        {
            AppendLayer(sb, c, depth + 1);
        }
    }
}
