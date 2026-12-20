namespace Hammock.Persistence.Tests;

public sealed class ProjectFormatTests
{
    [Theory]
    [InlineData("assets/frame.png", true)]
    [InlineData("assets/icons/cost.svg", true)]
    [InlineData("fonts/Display.otf", true)]
    [InlineData("assets/frame.png.partial", false)]
    [InlineData("assets/.DS_Store", false)]
    [InlineData("assets/Thumbs.db", false)]
    [InlineData("cards/01.json", false)]
    [InlineData("project.json", false)]
    [InlineData(".hammock/cache.bin", false)]
    [InlineData("assetsx/frame.png", false)]
    public void The_leads_own_files_are_those_in_the_graphics_and_fonts_folders(string path, bool own) =>
        Assert.Equal(own, ProjectFormat.IsOwnFile(path));
}
