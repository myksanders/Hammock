using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Hammock.Print.Pdf;

/// <summary>A reference to an indirect object ("12 0 R").</summary>
internal readonly record struct PdfRef(int Number)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Number} 0 R");
}

/// <summary>
/// The lowest PDF layer: numbered objects, streams, the cross-reference table and the trailer. Knows nothing about
/// cards, colour or graphics. Grown from the print spike (spikes/PrintPdf).
/// </summary>
internal sealed class PdfFile
{
    private readonly List<byte[]?> _objects = [];

    public PdfRef Reserve()
    {
        _objects.Add(null);
        return new PdfRef(_objects.Count);
    }

    public PdfRef Add(string value)
    {
        var r = Reserve();
        Set(r, value);
        return r;
    }

    public void Set(PdfRef r, string value) => _objects[r.Number - 1] = Encoding.Latin1.GetBytes(value);

    /// <summary>Adds a stream, compressed unless told otherwise; <paramref name="dictionary"/> goes into its dictionary.</summary>
    public PdfRef AddStream(ReadOnlySpan<byte> data, string dictionary = "", bool compress = true)
    {
        var r = Reserve();
        SetStream(r, data, dictionary, compress);
        return r;
    }

    public void SetStream(PdfRef r, ReadOnlySpan<byte> data, string dictionary = "", bool compress = true)
    {
        var body = compress ? Deflate(data) : data.ToArray();
        var filter = compress ? "/Filter /FlateDecode " : "";
        using var ms = new MemoryStream();
        ms.Write(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< {dictionary} {filter}/Length {body.Length} >>\nstream\n")));
        ms.Write(body);
        ms.Write("\nendstream"u8);
        _objects[r.Number - 1] = ms.ToArray();
    }

    public void Save(Stream output, PdfRef catalog, PdfRef info, byte[] documentId)
    {
        ArgumentNullException.ThrowIfNull(output);
        var counted = new CountingStream(output);
        void Write(string s) => counted.Write(Encoding.Latin1.GetBytes(s));
        var offsets = new long[_objects.Count];
        Write("%PDF-1.6\n");
        counted.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']); // marks the file as binary
        for (var i = 0; i < _objects.Count; i++)
        {
            offsets[i] = counted.Written;
            Write(string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n"));
            counted.Write(_objects[i] ?? throw new InvalidOperationException($"Object {i + 1} was reserved but never set."));
            Write("\nendobj\n");
        }

        var xref = counted.Written;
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

    /// <summary>A PDF text string, escaped. Text beyond ASCII is written as UTF-16BE with a byte order mark.</summary>
    public static string Text(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.All(c => c is >= ' ' and < (char)0x7F))
        {
            return "(" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal) + ")";
        }

        return "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(s)) + ">";
    }

    /// <summary>A number as PDF writes it: invariant, at most four decimals, no exponent.</summary>
    public static string Num(double v)
    {
        var rounded = Math.Round(v, 4);
        return (rounded == 0 ? 0 : rounded).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static byte[] Deflate(ReadOnlySpan<byte> data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }

    /// <summary>Counts what is written, so offsets are right whatever the stream (a file, a pipe, a network).</summary>
    private sealed class CountingStream(Stream inner)
    {
        public long Written { get; private set; }

        public void Write(ReadOnlySpan<byte> bytes)
        {
            inner.Write(bytes);
            Written += bytes.Length;
        }
    }
}
