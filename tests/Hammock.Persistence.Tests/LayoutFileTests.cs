using System.IO.Compression;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Persistence.Tests;

/// <summary>A starting layout's file (ADR 0056): a small project in one archive.</summary>
public sealed class LayoutFileTests
{
    private static readonly byte[] Font = [1, 2, 3];

    private static LayoutContents Sample() => new(
        new Sample(1).Document.Current,
        new Dictionary<string, byte[]> { ["fonts/Marcellus.ttf"] = Font, ["assets/frames/oak.png"] = [4, 5], ["sample.jpg"] = [6] });

    [Fact]
    public void A_layout_reads_back_as_it_was_written_and_always_writes_the_same_bytes()
    {
        var layout = Sample();

        var bytes = LayoutFile.Write(layout);
        var read = LayoutFile.Read(bytes);

        Assert.Equal(Model.Tests.Editing.Sample.Fingerprint(layout.Project), Model.Tests.Editing.Sample.Fingerprint(read.Project));
        Assert.Equal(["assets/frames/oak.png", "fonts/Marcellus.ttf", "sample.jpg"], read.Files.Keys);
        Assert.Equal(Font, read.Files["fonts/Marcellus.ttf"]);
        Assert.Equal(bytes, LayoutFile.Write(read));
    }

    [Fact]
    public void A_layout_from_an_earlier_format_is_upgraded_like_any_project()
    {
        var project = Project.Create("Old", "Set");
        var template = Template.Create("Old", PhysicalSize.Cards.Poker);
        project = project with { Templates = project.Templates.Add(template.Id, template) };

        // Written as format 16, before symmetrical paths, by changing the numbers in its files.
        var old = Rewrite(LayoutFile.Write(new LayoutContents(project, new Dictionary<string, byte[]>())), (_, text) =>
            text.Replace($"\"format\": {ProjectFormat.CurrentVersion}", "\"format\": 16", StringComparison.Ordinal));

        Assert.Equal("Old", Assert.Single(LayoutFile.Read(old).Project.Templates.Values).Name);
    }

    [Fact]
    public void A_newer_layout_says_so_and_a_damaged_one_is_refused()
    {
        var bytes = LayoutFile.Write(Sample());

        var newer = Assert.Throws<ProjectLoadException>(() => LayoutFile.Read(Rewrite(bytes, (_, text) =>
            text.Replace($"\"format\": {ProjectFormat.CurrentVersion}", "\"format\": 999", StringComparison.Ordinal))));
        Assert.Equal(LoadProblem.NewerFormat, newer.Problem);

        Assert.Throws<ProjectLoadException>(() => LayoutFile.Read([]));
        Assert.Throws<ProjectLoadException>(() => LayoutFile.Read("not an archive"u8.ToArray()));
        Assert.Throws<ProjectLoadException>(() => LayoutFile.Read(bytes[..(bytes.Length / 2)]));
        Assert.Throws<ProjectLoadException>(() => LayoutFile.Read(Archive(("fonts/a.ttf", Font))));
    }

    [Theory]
    [InlineData("fonts/../../evil.ttf")]
    [InlineData("/fonts/evil.ttf")]
    [InlineData("assets\\..\\evil.png")]
    [InlineData("fonts/tool.exe")]
    [InlineData("assets/page.html")]
    [InlineData("profiles/press.icc")]
    [InlineData(".hammock/journal.json")]
    [InlineData("readme.txt")]
    public void Anything_that_is_not_part_of_a_layout_is_left_out(string path)
    {
        Assert.False(LayoutFile.IsLayoutFile(path));
        Assert.Throws<ArgumentException>(() => LayoutFile.Write(Sample() with { Files = new Dictionary<string, byte[]> { [path] = Font } }));

        var files = ProjectWriter.AllFiles(Sample().Project).Select(f => (f.Key, f.Value)).Append((path, Font));
        Assert.Empty(LayoutFile.Read(Archive([.. files])).Files);
    }

    [Fact]
    public void An_archive_holding_the_same_file_twice_is_refused()
    {
        var files = ProjectWriter.AllFiles(Sample().Project).Select(f => (f.Key, f.Value));

        Assert.Throws<ProjectLoadException>(() => LayoutFile.Read(Archive([.. files, ("fonts/a.ttf", Font), ("fonts/a.ttf", Font)])));
    }

    private static byte[] Archive(params (string Path, byte[] Bytes)[] files)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in files)
            {
                using var stream = zip.CreateEntry(path).Open();
                stream.Write(bytes);
            }
        }

        return buffer.ToArray();
    }

    private static byte[] Rewrite(byte[] layout, Func<string, string, string> change)
    {
        using var zip = new ZipArchive(new MemoryStream(layout), ZipArchiveMode.Read);
        return Archive([.. zip.Entries.Select(e =>
        {
            using var reader = new StreamReader(e.Open());
            return (e.FullName, System.Text.Encoding.UTF8.GetBytes(change(e.FullName, reader.ReadToEnd())));
        })]);
    }
}
