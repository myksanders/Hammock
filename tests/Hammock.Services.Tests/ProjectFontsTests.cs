using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

public sealed class ProjectFontsTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private ProjectFonts Fonts() => new(_temp.Sub("project"));

    private string Outside(string name, string content)
    {
        var path = _temp.Sub(name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void A_project_without_a_fonts_folder_has_no_font_files()
    {
        Assert.Empty(Fonts().Files());
    }

    [Fact]
    public void An_added_font_is_copied_into_the_fonts_folder()
    {
        var fonts = Fonts();

        var result = fonts.Add(Outside("Display.otf", "glyphs"));

        Assert.Equal(AddFontResult.Added, result);
        var file = Assert.Single(fonts.Files());
        Assert.Equal(Path.Combine(_temp.Sub("project"), "fonts", "Display.otf"), file);
        Assert.Equal("glyphs", File.ReadAllText(file));
    }

    [Fact]
    public void Adding_the_same_file_twice_changes_nothing()
    {
        var fonts = Fonts();
        var source = Outside("Display.ttf", "glyphs");
        fonts.Add(source);

        Assert.Equal(AddFontResult.AlreadyThere, fonts.Add(source));
        Assert.Single(fonts.Files());
    }

    [Fact]
    public void A_different_font_with_a_name_already_taken_is_kept_beside_it()
    {
        var fonts = Fonts();
        fonts.Add(Outside("Display.ttf", "first"));
        Directory.CreateDirectory(_temp.Sub("elsewhere"));

        var result = fonts.Add(Outside("elsewhere/Display.ttf", "second"));

        Assert.Equal(AddFontResult.Added, result);
        Assert.Equal(["Display (2).ttf", "Display.ttf"], fonts.Files().Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("readme.txt")]
    [InlineData("logo.png")]
    [InlineData("Display.woff2")]
    public void Only_font_files_can_be_added(string name)
    {
        var fonts = Fonts();

        Assert.Equal(AddFontResult.NotAFontFile, fonts.Add(Outside(name, "x")));
        Assert.Empty(fonts.Files());
    }

    [Fact]
    public void Other_files_in_the_fonts_folder_are_not_listed()
    {
        var fonts = Fonts();
        Directory.CreateDirectory(fonts.Folder);
        File.WriteAllText(Path.Combine(fonts.Folder, "OFL.txt"), "licence");
        File.WriteAllText(Path.Combine(fonts.Folder, "Body.TTF"), "glyphs");

        Assert.Equal(["Body.TTF"], fonts.Files().Select(Path.GetFileName));
    }
}
