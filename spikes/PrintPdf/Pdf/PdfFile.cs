using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Hammock.Spikes.PrintPdf.Pdf;

/// <summary>A reference to an indirect object ("12 0 R").</summary>
public readonly record struct PdfRef(int Number)
{
    public override string ToString() => $"{Number} 0 R";
}

/// <summary>
/// The lowest PDF layer: numbered objects, streams, cross-reference table, trailer.
/// Knows nothing about cards, colour or graphics.
/// </summary>
public sealed class PdfFile
{
    private readonly List<byte[]?> _objects = [];

    public PdfRef Reserve()
    {
        _objects.Add(null);
        return new PdfRef(_objects.Count);
    }

    public PdfRef Add(string dictionaryOrValue)
    {
        var r = Reserve();
        Set(r, dictionaryOrValue);
        return r;
    }

    public void Set(PdfRef r, string dictionaryOrValue) => _objects[r.Number - 1] = Encoding.Latin1.GetBytes(dictionaryOrValue);

    /// <summary>Adds a stream. <paramref name="extraDictionary"/> is inserted into the stream dictionary.</summary>
    public PdfRef AddStream(byte[] data, string extraDictionary = "", bool compress = true)
    {
        var r = Reserve();
        SetStream(r, data, extraDictionary, compress);
        return r;
    }

    public void SetStream(PdfRef r, byte[] data, string extraDictionary = "", bool compress = true)
    {
        var body = compress ? Deflate(data) : data;
        var filter = compress ? "/Filter /FlateDecode " : "";
        using var ms = new MemoryStream();
        var head = Encoding.Latin1.GetBytes($"<< {extraDictionary} {filter}/Length {body.Length.ToString(CultureInfo.InvariantCulture)} >>\nstream\n");
        ms.Write(head);
        ms.Write(body);
        ms.Write("\nendstream"u8);
        _objects[r.Number - 1] = ms.ToArray();
    }

    public void Save(Stream output, PdfRef catalog, PdfRef info, byte[] documentId)
    {
        var offsets = new long[_objects.Count];
        void Write(string s) => output.Write(Encoding.Latin1.GetBytes(s));

        Write("%PDF-1.6\n");
        output.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']); // marks the file as binary
        for (var i = 0; i < _objects.Count; i++)
        {
            offsets[i] = output.Position;
            Write($"{i + 1} 0 obj\n");
            output.Write(_objects[i] ?? throw new InvalidOperationException($"Object {i + 1} reserved but never set"));
            Write("\nendobj\n");
        }

        var xref = output.Position;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }

        var id = Convert.ToHexString(documentId);
        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {_objects.Count + 1} /Root {catalog} /Info {info} /ID [<{id}> <{id}>] >>\nstartxref\n{xref}\n%%EOF\n");
        Write(sb.ToString());
    }

    /// <summary>A PDF literal string, escaped. Non-Latin-1 text is written as UTF-16BE with a BOM.</summary>
    public static string Text(string s)
    {
        if (s.All(c => c < 0x80))
        {
            return "(" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal) + ")";
        }

        return "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(s)) + ">";
    }

    /// <summary>A PDF name, e.g. /Foil. Characters outside the safe set are #-escaped.</summary>
    public static string Name(string s)
    {
        var sb = new StringBuilder("/");
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            if (b is > 0x20 and < 0x7F and not (byte)'#' and not (byte)'/' and not (byte)'(' and not (byte)')' and not (byte)'<' and not (byte)'>' and not (byte)'[' and not (byte)']' and not (byte)'{' and not (byte)'}' and not (byte)'%')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append(CultureInfo.InvariantCulture, $"#{b:X2}");
            }
        }

        return sb.ToString();
    }

    public static string Num(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);

    private static byte[] Deflate(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }
}
