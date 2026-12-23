using System.Text;

namespace Hammock.Print.Pdf;

/// <summary>The named resources one content stream uses: graphics states, patterns and XObjects.</summary>
internal sealed class PdfResources
{
    private readonly Dictionary<PdfRef, string> _states = [];
    private readonly Dictionary<PdfRef, string> _patterns = [];
    private readonly Dictionary<PdfRef, string> _objects = [];

    public string State(PdfRef r) => Name(_states, r, "GS");

    public string Pattern(PdfRef r) => Name(_patterns, r, "P");

    public string XObject(PdfRef r) => Name(_objects, r, "X");

    public string Dictionary()
    {
        var sb = new StringBuilder("<< /ProcSet [/PDF /ImageC] ");
        Append(sb, "ExtGState", _states);
        Append(sb, "Pattern", _patterns);
        Append(sb, "XObject", _objects);
        return sb.Append(">>").ToString();
    }

    private static string Name(Dictionary<PdfRef, string> names, PdfRef r, string prefix)
    {
        if (!names.TryGetValue(r, out var name))
        {
            name = $"/{prefix}{names.Count + 1}";
            names[r] = name;
        }

        return name;
    }

    private static void Append(StringBuilder sb, string kind, Dictionary<PdfRef, string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        sb.Append('/').Append(kind).Append(" << ");
        foreach (var (r, name) in names)
        {
            sb.Append(name).Append(' ').Append(r).Append(' ');
        }

        sb.Append(">> ");
    }
}
