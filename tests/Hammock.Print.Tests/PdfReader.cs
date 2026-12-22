using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Hammock.Print.Tests;

/// <summary>Just enough of a PDF reader to check what Hammock writes: its objects, with streams decompressed.</summary>
internal sealed partial class PdfReader
{
    public PdfReader(byte[] bytes)
    {
        Bytes = bytes;
        Text = Encoding.Latin1.GetString(bytes);
        foreach (Match m in ObjectPattern().Matches(Text))
        {
            var number = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            Offsets[number] = m.Index;
            var body = m.Groups[2].Value;
            var stream = body.IndexOf(">>\nstream\n", StringComparison.Ordinal);
            if (stream < 0)
            {
                Objects[number] = body;
                continue;
            }

            Objects[number] = body[..(stream + 2)];
            var data = Encoding.Latin1.GetBytes(body[(stream + 10)..body.LastIndexOf("\nendstream", StringComparison.Ordinal)]);
            Streams[number] = body.Contains("/FlateDecode", StringComparison.Ordinal) ? Inflate(data) : data;
        }
    }

    public byte[] Bytes { get; }

    public string Text { get; }

    public Dictionary<int, string> Objects { get; } = [];

    public Dictionary<int, byte[]> Streams { get; } = [];

    public Dictionary<int, int> Offsets { get; } = [];

    public IEnumerable<string> Pages => Objects.Values.Where(o => o.Contains("/Type /Page ", StringComparison.Ordinal));

    public string StreamText(int number) => Encoding.Latin1.GetString(Streams[number]);

    /// <summary>The content streams of every page, as text.</summary>
    public IEnumerable<string> PageContents =>
        Pages.Select(p => StreamText(int.Parse(ContentsPattern().Match(p).Groups[1].Value, CultureInfo.InvariantCulture)));

    /// <summary>Every content stream in the file: pages and the forms they use.</summary>
    public string AllContent => string.Join('\n', Streams.Where(s => !Objects[s.Key].Contains("/Subtype /Image", StringComparison.Ordinal)).Select(s => StreamText(s.Key)));

    public static double[] Numbers(string array) =>
        [.. array.Trim('[', ']', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => double.Parse(n, CultureInfo.InvariantCulture))];

    private static byte[] Inflate(byte[] data)
    {
        using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    [GeneratedRegex(@"(\d+) 0 obj\n(.*?)\nendobj\n", RegexOptions.Singleline)]
    private static partial Regex ObjectPattern();

    [GeneratedRegex(@"/Contents (\d+) 0 R")]
    private static partial Regex ContentsPattern();
}
