using System.Collections.Immutable;
using System.Text;

namespace Hammock.Persistence.Csv;

/// <summary>
/// Reads CSV as spreadsheets write it (RFC 4180): quoted cells with "" for a quote, line breaks inside quotes,
/// any of CRLF, LF or CR between rows. Detects UTF-8/UTF-16 byte order marks, falls back to Latin-1 for
/// files that aren't UTF-8, and detects a semicolon or tab delimiter (European Excel uses semicolons).
/// </summary>
public static class CsvReader
{
    public static CsvTable Read(ReadOnlySpan<byte> bytes)
    {
        var (text, encoding) = Decode(bytes);
        var delimiter = DetectDelimiter(text);
        return new CsvTable(Parse(text, delimiter), delimiter, encoding);
    }

    public static CsvTable ReadFile(string path) => Read(File.ReadAllBytes(path));

    private static (string Text, CsvEncoding Encoding) Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return (Encoding.UTF8.GetString(bytes[3..]), CsvEncoding.Utf8WithBom);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return (Encoding.Unicode.GetString(bytes[2..]), CsvEncoding.Utf16);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return (Encoding.BigEndianUnicode.GetString(bytes[2..]), CsvEncoding.Utf16);
        }

        try
        {
            return (new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), CsvEncoding.Utf8);
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.Latin1.GetString(bytes), CsvEncoding.Latin1);
        }
    }

    // The delimiter that occurs most often outside quotes on the first line; comma when there's a tie or none.
    private static char DetectDelimiter(string text)
    {
        var counts = new Dictionary<char, int> { [','] = 0, [';'] = 0, ['\t'] = 0 };
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c is '\r' or '\n')
            {
                break;
            }
            else if (!quoted && counts.TryGetValue(c, out var n))
            {
                counts[c] = n + 1;
            }
        }

        var best = counts.MaxBy(kv => kv.Value);
        return best.Value > counts[','] ? best.Key : ',';
    }

    private static ImmutableArray<ImmutableArray<string>> Parse(string text, char delimiter)
    {
        var rows = ImmutableArray.CreateBuilder<ImmutableArray<string>>();
        var row = ImmutableArray.CreateBuilder<string>();
        var cell = new StringBuilder();
        var line = 1;
        var i = 0;
        var atCellStart = true;
        var rowHasContent = false;

        void EndCell()
        {
            row.Add(cell.ToString());
            cell.Clear();
            atCellStart = true;
        }

        void EndRow()
        {
            EndCell();
            rows.Add(row.ToImmutable());
            row.Clear();
            rowHasContent = false;
        }

        while (i < text.Length)
        {
            var c = text[i];
            if (atCellStart && c == '"')
            {
                // A quoted cell: read to the closing quote; "" is a literal quote.
                var startLine = line;
                i++;
                while (true)
                {
                    if (i >= text.Length)
                    {
                        throw new CsvException($"A quoted cell starting on line {startLine} is never closed.", startLine);
                    }

                    if (text[i] == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            cell.Append('"');
                            i += 2;
                            continue;
                        }

                        i++;
                        break;
                    }

                    // Line breaks inside a cell are stored as "\n" whatever the file used.
                    if (text[i] == '\r')
                    {
                        line++;
                        cell.Append('\n');
                        i += i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                        continue;
                    }

                    if (text[i] == '\n')
                    {
                        line++;
                    }

                    cell.Append(text[i++]);
                }

                atCellStart = false;
                rowHasContent = true;

                // Anything between the closing quote and the next delimiter is kept, as spreadsheets do.
                continue;
            }

            if (c == delimiter)
            {
                EndCell();
                rowHasContent = true;
                i++;
            }
            else if (c is '\r' or '\n')
            {
                EndRow();
                line++;
                i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
            }
            else
            {
                cell.Append(c);
                atCellStart = false;
                rowHasContent = true;
                i++;
            }
        }

        if (rowHasContent || cell.Length > 0 || row.Count > 0)
        {
            EndRow();
        }

        return rows.ToImmutable();
    }
}
