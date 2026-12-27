using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

public sealed class ProjectAssetsTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private ProjectAssets Assets() => new(_temp.Sub("project"));

    private string Outside(string name, string content)
    {
        var path = _temp.Sub(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void A_placed_picture_is_copied_into_the_assets_folder()
    {
        var assets = Assets();

        var asset = assets.Add(Outside("Frame.PNG", "pixels"));

        Assert.Equal("Frame.png", asset);
        Assert.Equal("pixels", File.ReadAllText(Path.Combine(_temp.Sub("project"), "assets", "Frame.png")));
        Assert.Empty(Directory.GetFiles(assets.Folder, "*.partial"));
    }

    [Fact]
    public void The_same_picture_placed_twice_is_copied_once()
    {
        var assets = Assets();
        var source = Outside("frame.png", "pixels");

        Assert.Equal("frame.png", assets.Add(source));
        Assert.Equal("frame.png", assets.Add(source));
        Assert.Single(Directory.GetFiles(assets.Folder));
    }

    [Fact]
    public void A_changed_picture_of_the_same_name_is_kept_beside_the_old_one()
    {
        var assets = Assets();
        assets.Add(Outside("frame.png", "old pixels"));

        var asset = assets.Add(Outside(Path.Combine("newer", "frame.png"), "new pixels"));

        Assert.Equal("frame (2).png", asset);
        Assert.Equal("old pixels", File.ReadAllText(Path.Combine(assets.Folder, "frame.png")));
        Assert.Equal("new pixels", File.ReadAllText(Path.Combine(assets.Folder, "frame (2).png")));
    }

    [Theory]
    [InlineData("drawing.svg")]
    [InlineData("notes.txt")]
    public void Only_pictures_are_copied_in(string name)
    {
        var assets = Assets();

        Assert.Null(assets.Add(Outside(name, "words")));
        Assert.False(Directory.Exists(assets.Folder));
    }

    [Fact]
    public void A_picture_name_finds_its_file()
    {
        var assets = Assets();

        Assert.Equal(Path.Combine(assets.Folder, "icons", "attack.png"), assets.PathOf("icons/attack.png"));
    }

    [Theory]
    [InlineData("../secret.png")]
    [InlineData("icons/../../secret.png")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\secret.png")]
    [InlineData("")]
    public void A_picture_name_never_reaches_outside_the_folder(string asset)
    {
        Assert.Null(Assets().PathOf(asset));
    }

    [Fact]
    public void A_missing_file_cannot_be_placed()
    {
        Assert.ThrowsAny<IOException>(() => Assets().Add(_temp.Sub("gone.png")));
    }

    [Fact]
    public void Every_picture_of_the_project_is_listed_by_the_name_templates_use()
    {
        var assets = Assets();
        Assert.Empty(assets.All());
        Directory.CreateDirectory(Path.Combine(assets.Folder, "icons"));
        foreach (var file in (string[])["paper.png", "Attack.webp", "notes.txt"])
        {
            File.WriteAllText(Path.Combine(assets.Folder, file), "x");
            File.WriteAllText(Path.Combine(assets.Folder, "icons", file), "x");
        }

        Assert.Equal(["Attack.webp", "icons/Attack.webp", "icons/paper.png", "paper.png"], assets.All());
        Assert.True(assets.Has("icons/paper.png"));
        Assert.False(assets.Has("icons/gone.png"));
        Assert.False(assets.Has("../secret.png"));
    }
}
