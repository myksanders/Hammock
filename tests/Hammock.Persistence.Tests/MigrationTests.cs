using System.Text.Json.Nodes;
using Hammock.Tests.Shared;

namespace Hammock.Persistence.Tests;

/// <summary>
/// The upgrade path for older projects. These tests invent a "format 0" (fields called "title" instead of
/// "name") and a migration for it, and check the machinery end to end through the real 1 → 2 → 3 steps too.
/// </summary>
public sealed class MigrationTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public MigrationTests()
    {
        ProjectFolder.Create(Game, Golden.Project());

        // Turn the folder into "format 0".
        foreach (var file in Directory.EnumerateFiles(Game, "*.json", SearchOption.AllDirectories))
        {
            var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            json["format"] = 0;
            if (json["fields"] is JsonArray fields)
            {
                foreach (var field in fields.Select(f => f!.AsObject()))
                {
                    field["title"] = field["name"]!.DeepClone();
                    field.Remove("name");
                }
            }

            File.WriteAllText(file, json.ToJsonString());
        }
    }

    private string Game => _temp.Sub("game");

    private static Migration[] Upgrades => [new TitleToName(), .. ProjectFormat.Migrations];

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void An_older_project_opens_through_its_migrations()
    {
        var opened = ProjectFolder.Open(Game, Upgrades, ProjectFormat.CurrentVersion);

        Assert.Equal(0, opened.OpenedVersion);
        Assert.True(opened.NeedsUpgrade);
        Assert.Equal("Keywords", opened.Saved.Schema.Fields[3].Name);
    }

    [Fact]
    public void Opening_an_older_project_does_not_change_its_files()
    {
        var before = RoundTripTests.Snapshot(Game);

        ProjectFolder.Open(Game, Upgrades, ProjectFormat.CurrentVersion);

        Assert.Equal(before, RoundTripTests.Snapshot(Game));
    }

    [Fact]
    public void The_first_save_backs_up_the_old_files_then_rewrites_them_all_in_the_new_format()
    {
        var before = RoundTripTests.Snapshot(Game);
        var opened = ProjectFolder.Open(Game, Upgrades, ProjectFormat.CurrentVersion);

        var written = opened.Save(opened.Saved);

        Assert.Equal(before.Count - 1, written); // every file but .gitignore
        Assert.False(opened.NeedsUpgrade);
        Assert.Equal(RoundTripTests.Snapshot(Golden.Folder), RoundTripTests.Snapshot(Game)); // the current format, as the golden files
        var backup = Assert.Single(Directory.GetDirectories(Path.Combine(Game, ".hammock", "backups")));
        Assert.StartsWith("format-0-", Path.GetFileName(backup), StringComparison.Ordinal);
        Assert.Equal(before.Count - 1, Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public void A_format_with_no_migration_is_refused_clearly()
    {
        var refused = Assert.Throws<ProjectLoadException>(() => ProjectFolder.Open(Game, [], 1));

        Assert.Equal(LoadProblem.Corrupt, refused.Problem);
        Assert.Contains("format 0", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_migration_that_fails_is_reported_and_changes_nothing()
    {
        var before = RoundTripTests.Snapshot(Game);

        var refused = Assert.Throws<ProjectLoadException>(() => ProjectFolder.Open(Game, [new Broken()], 1));

        Assert.Contains("Upgrading from format 0", refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, RoundTripTests.Snapshot(Game));
    }

    private sealed class TitleToName : Migration
    {
        public override int FromVersion => 0;

        public override void Apply(ProjectFiles files)
        {
            foreach (var field in files.Files[ProjectFormat.SchemaFile]["fields"]!.AsArray().Select(f => f!.AsObject()))
            {
                field["name"] = field["title"]!.DeepClone();
                field.Remove("title");
            }
        }
    }

    private sealed class Broken : Migration
    {
        public override int FromVersion => 0;

        public override void Apply(ProjectFiles files) => throw new InvalidOperationException("Something went wrong.");
    }
}
