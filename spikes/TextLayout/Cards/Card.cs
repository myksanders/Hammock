using System.Text;

namespace Hammock.Spikes.TextLayout.Cards;

/// <summary>A card as read from the sheet. (In Hammock proper, fields come from the project's schema.)</summary>
public sealed record Card(string Number, string Deck, string Name, string Type, string Target, string Effect, string Art, string Flavor, string Attribution, string Language = "en");

public static class CardCsv
{
    /// <summary>Reads the Veritas-style sheet: header row, then one card per row. Rows with no name are skipped.</summary>
    public static IReadOnlyList<Card> Load(string path)
    {
        var rows = Parse(File.ReadAllText(path, Encoding.UTF8));
        var header = rows[0].Select(h => h.Trim()).ToList();
        string Get(IReadOnlyList<string> row, string column)
        {
            var i = header.IndexOf(column);
            return i >= 0 && i < row.Count ? row[i] : "";
        }

        return rows.Skip(1)
            .Where(r => !string.IsNullOrWhiteSpace(Get(r, "Cardname")))
            .Select(r => new Card(
                Get(r, "#").Trim(),
                Get(r, "DeckName").Trim(),
                Get(r, "Cardname"),
                Get(r, "Type").Trim(),
                Get(r, "Target").Trim(),
                Get(r, "Effect"),
                Get(r, "CardArt").Trim(),
                Get(r, "Flavor"),
                Get(r, "Flavor Attribution or Source")))
            .ToList();
    }

    /// <summary>RFC 4180 CSV: quoted fields, doubled quotes, newlines inside quotes.</summary>
    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}
