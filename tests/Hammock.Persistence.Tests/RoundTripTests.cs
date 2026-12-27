using Hammock.Model.Units;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Tests.Shared;

namespace Hammock.Persistence.Tests;

public sealed class RoundTripTests
{
    [Fact]
    public void A_saved_project_opens_with_exactly_the_same_content()
    {
        using var temp = new TempFolder();
        var project = Golden.Project();

        ProjectFolder.Create(temp.Sub("game"), project);
        var opened = ProjectFolder.Open(temp.Sub("game"));

        Assert.Equal(Sample.Fingerprint(project), Sample.Fingerprint(opened.Saved));
        Assert.Equal(ProjectFormat.CurrentVersion, opened.OpenedVersion);
        Assert.False(opened.NeedsUpgrade);
    }

    [Fact]
    public void Project_files_held_in_memory_decode_to_the_same_project_and_other_files_are_ignored()
    {
        var project = Golden.Project();
        var files = new Dictionary<string, byte[]>(ProjectWriter.AllFiles(project))
        {
            [ProjectFormat.GitIgnoreFile] = ProjectFormat.GitIgnoreContent(),
            ["art/wolf.png"] = [1, 2, 3],
            ["cards/notes/readme.json"] = "not json"u8.ToArray(),
        };

        var decoded = ProjectReader.Decode(ProjectReader.ReadFiles(files), ProjectFormat.Migrations).Project;

        Assert.Equal(Sample.Fingerprint(project), Sample.Fingerprint(decoded));
    }

    [Fact]
    public void Files_held_in_memory_without_project_json_are_not_a_project() =>
        Assert.Equal(LoadProblem.NotAProject,
            Assert.Throws<ProjectLoadException>(() => ProjectReader.ReadFiles(new Dictionary<string, byte[]>())).Problem);

    [Fact]
    public void Opening_and_saving_again_writes_byte_identical_files()
    {
        using var temp = new TempFolder();
        ProjectFolder.Create(temp.Sub("a"), Golden.Project());

        ProjectFolder.Create(temp.Sub("b"), ProjectFolder.Open(temp.Sub("a")).Saved);

        Assert.Equal(Snapshot(temp.Sub("a")), Snapshot(temp.Sub("b")));
    }

    [Fact]
    public void The_file_format_has_not_changed_by_accident()
    {
        // TestData/format-v20 holds the golden project as format 20 writes it. If this fails, the files Hammock
        // writes changed: either undo that, or introduce format 21 with a migration (ADR 0012).
        var expected = Snapshot(Golden.Folder);

        var written = ProjectWriter.AllFiles(Golden.Project());

        Assert.Equal(expected.Keys.Where(k => k != ".gitignore"), written.Keys);
        foreach (var (path, bytes) in written)
        {
            Assert.True(expected[path].SequenceEqual(bytes), $"{path} is written differently than in format 20.");
        }
    }

    [Fact]
    public void The_golden_files_open_as_the_golden_project()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.Folder, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));

        Assert.Equal(Sample.Fingerprint(Golden.Project()), Sample.Fingerprint(opened.Saved));
    }

    [Fact]
    public void A_format_19_project_opens_as_plain_ink_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV19, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(19, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV19()), Sample.Fingerprint(opened.Saved));
        Assert.Equal(ProjectFinishes.Default, opened.Saved.Finishes);

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV19()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_18_project_opens_with_its_looks_as_they_were_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV18, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(18, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV18()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV18()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_17_project_opens_with_the_usual_ink_limit_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV17, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(17, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal([300, 300], opened.Saved.PrintSetups.Select(s => s.InkLimit));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV17()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV17()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_16_project_opens_with_paths_whole_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV16, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(16, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.All(opened.Saved.Templates.Values.SelectMany(t => t.AllLayers()).OfType<PathLayer>(), p => Assert.Null(p.Mirror));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV16()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV16()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_15_project_opens_blending_normally_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV15, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(15, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.All(opened.Saved.Templates.Values.SelectMany(t => t.Layers), l => Assert.Equal(LayerBlend.Normal, l.Blend));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV15()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV15()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_14_project_opens_with_the_usual_light_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV14, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(14, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(GlobalLight.Default, opened.Saved.Light);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV14()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV14()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_13_project_opens_with_no_looks_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV13, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(13, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.All(opened.Saved.Templates.Values, t => Assert.Empty(t.Looks));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV13()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV13()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_12_project_opens_with_no_print_setups_or_backs_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV12, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(12, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Empty(opened.Saved.PrintSetups);
        Assert.All(opened.Saved.Templates.Values, t => Assert.Null(t.Back));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV12()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV12()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_11_project_opens_with_no_guides_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV11, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(11, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.All(opened.Saved.Templates.Values, t => Assert.Empty(t.Guides));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV11()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV11()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_10_project_opens_with_no_space_between_paragraphs_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV10, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(10, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.All(opened.Saved.ParagraphStyles, s => Assert.Equal((Length.Zero, TextStyle.DefaultBullet, (Length?)null), (s.Style.SpaceBetween, s.Style.Bullet, s.Style.BulletIndent)));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV10()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV10()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_9_project_opens_with_no_keywords_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV9, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(9, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Empty(opened.Saved.Keywords);
        Assert.Equal(CharacterStyle.ItalicText, opened.Saved.ReminderStyle);
        Assert.All(opened.Saved.Templates.Values, t => Assert.True(t.Reminders));
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV9()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV9()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_8_project_opens_with_no_symbols_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV8, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(8, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Empty(opened.Saved.Symbols);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV8()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV8()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_7_project_opens_with_each_frames_words_as_one_paragraph_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV7, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(7, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV7()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV7()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_6_project_opens_with_its_visible_bindings_as_show_conditions_and_its_first_save_upgrades_it()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV6, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(6, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV6()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV6()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_5_project_opens_and_its_first_save_upgrades_it_to_the_current_format()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV5, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(5, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV5()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV5()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_4_project_opens_and_its_first_save_upgrades_it_to_the_current_format()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV4, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(4, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV4()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV4()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_3_project_opens_and_its_first_save_upgrades_it_to_the_current_format()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV3, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(3, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV3()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV3()), f => Assert.Equal(f.Value, files[f.Key]));
    }

    [Fact]
    public void A_format_2_project_opens_and_its_first_save_upgrades_it_to_the_current_format()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV2, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(2, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV2()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.Equal(ProjectWriter.AllFiles(Golden.ProjectV2()).Keys.Append(".gitignore").Order(StringComparer.Ordinal), files.Keys);
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV2()), f => Assert.Equal(f.Value, files[f.Key]));
        Assert.StartsWith("format-2-", Path.GetFileName(Assert.Single(Directory.GetDirectories(Path.Combine(temp.Sub("game"), ".hammock", "backups")))), StringComparison.Ordinal);
    }

    [Fact]
    public void A_format_1_project_opens_and_its_first_save_upgrades_it_to_the_current_format()
    {
        using var temp = new TempFolder();
        CopyFolder(Golden.FolderV1, temp.Sub("game"));

        var opened = ProjectFolder.Open(temp.Sub("game"));
        Assert.Equal(1, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal(Sample.Fingerprint(Golden.ProjectV1()), Sample.Fingerprint(opened.Saved));

        opened.Save(opened.Saved);

        var files = Snapshot(temp.Sub("game"));
        Assert.Equal(ProjectWriter.AllFiles(Golden.ProjectV1()).Keys.Append(".gitignore").Order(StringComparer.Ordinal), files.Keys);
        Assert.All(ProjectWriter.AllFiles(Golden.ProjectV1()), f => Assert.Equal(f.Value, files[f.Key]));
        Assert.StartsWith("format-1-", Path.GetFileName(Assert.Single(Directory.GetDirectories(Path.Combine(temp.Sub("game"), ".hammock", "backups")))), StringComparison.Ordinal);
    }

    [Fact]
    public void Numbers_keep_the_digits_they_were_written_with()
    {
        var text = System.Text.Encoding.UTF8.GetString(ProjectWriter.CardFile(Golden.Project().Cards.Values.First()));

        Assert.Contains(": 1.50", text, StringComparison.Ordinal);
        Assert.Contains("Ragà", text, StringComparison.Ordinal);
        Assert.Contains("\\\"Grin\\\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.EndsWith("}\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_project_folder_keeps_working_files_out_of_snapshots()
    {
        using var temp = new TempFolder();

        ProjectFolder.Create(temp.Sub("game"), Golden.Project());

        Assert.Contains(".hammock/", File.ReadAllText(Path.Combine(temp.Sub("game"), ".gitignore")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_is_only_created_in_an_empty_folder()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.Sub("something.txt"), "keep me");

        Assert.Throws<IOException>(() => ProjectFolder.Create(temp.Path, Golden.Project()));
    }

    internal static SortedDictionary<string, byte[]> Snapshot(string folder) => new(
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(folder, f).StartsWith(".hammock", StringComparison.Ordinal))
            .ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllBytes),
        StringComparer.Ordinal);

    internal static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
