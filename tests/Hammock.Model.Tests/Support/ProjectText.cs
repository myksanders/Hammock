using System.Globalization;
using System.Text;
using Hammock.Model.Projects;

namespace Hammock.Model.Tests.Support;

/// <summary>
/// A project's whole content as text, independent of object identity: two projects with the same content
/// give the same text. Used to prove that undo restores content exactly, not merely some object.
/// </summary>
internal static class ProjectText
{
    public static string Of(Project p)
    {
        var sb = new StringBuilder();
        sb.Append("project ").Append(p.Name).Append('\n');
        foreach (var f in p.Fields)
        {
            sb.Append("field ").Append(f.Id).Append(' ').Append(f.Name).Append(' ').Append(f.Type)
                .Append(" [").AppendJoin(", ", f.Choices).Append("]\n");
        }

        foreach (var s in p.Sets)
        {
            sb.Append("set ").Append(s.Id).Append(' ').Append(s.Name).Append(' ').Append(s.CardSize).Append('\n');
        }

        foreach (var (id, card) in p.Cards)
        {
            sb.Append("card ").Append(id).Append(" in ").Append(card.SetId);
            foreach (var (field, value) in card.Values.OrderBy(kv => kv.Key))
            {
                sb.Append(" | ").Append(field).Append('=').Append(value switch
                {
                    TextValue t => "text:" + t.Text,
                    NumberValue n => "number:" + n.Number.ToString(CultureInfo.InvariantCulture),
                    ChoiceValue c => "choice:" + c.Choice,
                    _ => "?" + value.GetType().Name,
                });
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }
}
