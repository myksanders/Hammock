using System.Text.RegularExpressions;
using Hammock.Tests.Shared;

namespace Hammock.Architecture.Tests;

public sealed partial class XamlTests
{
    // A context menu opens in a popup, outside the window's visual tree, so a binding inside it that climbs to a
    // parent ($parent[...]) finds nothing and leaves its items unclickable (the swatch menu in 0.5.0).
    [GeneratedRegex(@"<ContextMenu\b.*?</ContextMenu>", RegexOptions.Singleline)]
    private static partial Regex ContextMenus();

    [Fact]
    public void Context_menus_never_bind_to_a_parent_control()
    {
        var offenders = Directory.GetFiles(Path.Combine(Repo.Root, "src"), "*.axaml", SearchOption.AllDirectories)
            .SelectMany(file => ContextMenus().Matches(File.ReadAllText(file))
                .Where(m => m.Value.Contains("$parent", StringComparison.Ordinal))
                .Select(_ => Path.GetFileName(file)))
            .ToList();

        Assert.Empty(offenders);
    }
}
