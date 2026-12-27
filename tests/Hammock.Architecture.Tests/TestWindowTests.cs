using System.Xml.Linq;
using Hammock.Tests.Shared;

namespace Hammock.Architecture.Tests;

/// <summary>The test of the 3D window (src/Hammock.App/CardIn3DTest) goes away with it.</summary>
public sealed class TestWindowTests
{
    [Fact]
    public void A_release_is_built_without_the_3D_test()
    {
        Assert.DoesNotContain("CardIn3DTest", File.ReadAllText(Path.Combine(Repo.Root, ".github", "workflows", "release.yml")), StringComparison.Ordinal);

        // Left out unless a build asks for it, whatever else a release's build sets.
        var app = XDocument.Load(Path.Combine(Repo.Root, "src", "Hammock.App", "Hammock.App.csproj"));
        var left = app.Descendants("Compile").Single(e => (string?)e.Attribute("Remove") == "CardIn3DTest/**");
        Assert.Equal("'$(CardIn3DTest)' != 'true'", (string?)left.Parent!.Attribute("Condition"));
        Assert.Empty(app.Descendants("CardIn3DTest"));
    }
}
