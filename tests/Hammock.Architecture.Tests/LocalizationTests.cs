using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Hammock.Architecture.Tests;

/// <summary>User-visible text lives in resource files so the app can be translated (vision §5.13).</summary>
public sealed partial class LocalizationTests
{
    // Attributes that show text to the user. A value that is not a markup extension ({…}) is hard-coded text.
    [GeneratedRegex("""\b(Text|Title|Content|Header|Watermark|PlaceholderText|ToolTip\.Tip)="(?!\{)([^"]*[A-Za-z][^"]*)""")]
    private static partial Regex LiteralText();

    [Fact]
    public void Xaml_contains_no_hard_coded_user_visible_text()
    {
        var offenders = Directory.GetFiles(Path.Combine(Repo.Root, "src"), "*.axaml", SearchOption.AllDirectories)
            .SelectMany(file => LiteralText().Matches(File.ReadAllText(file))
                .Select(m => $"{Path.GetFileName(file)}: {m.Value}"))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_string_resource_has_text()
    {
        var resx = XDocument.Load(Path.Combine(Repo.Root, "src", "Hammock.App", "Resources", "Strings.resx"));
        var entries = resx.Root!.Elements("data").ToList();

        Assert.NotEmpty(entries);
        Assert.All(entries, e => Assert.False(string.IsNullOrWhiteSpace((string?)e.Element("value")), (string?)e.Attribute("name")));
    }
}
