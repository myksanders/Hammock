using System.Text;
using Hammock.Tests.Shared;

namespace Hammock.Persistence.Tests;

/// <summary>A broken, foreign or too-new folder gives a clear reason, never a crash, and is never changed.</summary>
public sealed class LoadErrorTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public LoadErrorTests() => ProjectFolder.Create(Game, Golden.Project());

    private string Game => _temp.Sub("game");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_missing_folder_is_reported() =>
        Assert.Equal(LoadProblem.NotFound, Refusal(_temp.Sub("nowhere")).Problem);

    [Fact]
    public void A_folder_without_project_json_is_not_a_project()
    {
        Directory.CreateDirectory(_temp.Sub("photos"));

        Assert.Equal(LoadProblem.NotAProject, Refusal(_temp.Sub("photos")).Problem);
    }

    [Fact]
    public void A_project_from_a_newer_hammock_is_refused()
    {
        var next = $"\"format\": {ProjectFormat.CurrentVersion + 1}";
        foreach (var file in Directory.EnumerateFiles(Game, "*.json", SearchOption.AllDirectories))
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace($"\"format\": {ProjectFormat.CurrentVersion}", next, StringComparison.Ordinal));
        }

        var refused = Refusal(Game);

        Assert.Equal(LoadProblem.NewerFormat, refused.Problem);
        Assert.Equal(ProjectFormat.ProjectFile, refused.File);
    }

    [Fact]
    public void Files_from_different_format_versions_are_refused()
    {
        Rewrite(ProjectFormat.SchemaFile, s => s.Replace($"\"format\": {ProjectFormat.CurrentVersion}", "\"format\": 0", StringComparison.Ordinal));

        var refused = Refusal(Game);

        Assert.Equal(LoadProblem.Corrupt, refused.Problem);
        Assert.Equal(ProjectFormat.SchemaFile, refused.File);
    }

    [Theory]
    [InlineData("\"01900000000070008000000000000003\": \"Unit\"", "\"01900000000070008000000000000003\": 42", "doesn't fit")]
    [InlineData("\"name\": \"Golden game\"", "\"title\": \"Golden game\"", "\"name\"")]
    [InlineData("\"cardWidth\": \"63mm\"", "\"cardWidth\": \"63px\"", "cardWidth")]
    [InlineData("\"type\": \"choice\"", "\"type\": \"colour\"", "colour")]
    [InlineData("\"type\": \"ellipse\"", "\"type\": \"hexagon\"", "hexagon")]
    [InlineData("\"rgb\": \"#1A2B3C\"", "\"rgb\": \"#1A2B\"", "#FF8800")]
    [InlineData("\"join\": \"round\"", "\"join\": \"wavy\"", "wavy")]
    [InlineData("\"path\": \"M0 0 L10 0", "\"path\": \"M0 0 Q10 0", "path")]
    public void A_file_laid_out_wrongly_names_the_file_and_the_problem(string from, string to, string mentioned)
    {
        var file = Directory.EnumerateFiles(Game, "*.json", SearchOption.AllDirectories)
            .First(f => File.ReadAllText(f).Contains(from, StringComparison.Ordinal));
        File.WriteAllText(file, File.ReadAllText(file).Replace(from, to, StringComparison.Ordinal));

        var refused = Refusal(Game);

        Assert.Equal(LoadProblem.Corrupt, refused.Problem);
        Assert.Equal(Path.GetRelativePath(Game, file).Replace('\\', '/'), refused.File);
        Assert.Contains(mentioned, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_card_file_whose_name_does_not_match_its_card_is_refused()
    {
        var file = Directory.EnumerateFiles(Path.Combine(Game, "cards")).First();
        File.Move(file, Path.Combine(Game, "cards", "0190000000007000800000000000ffff.json"));

        Assert.Equal(LoadProblem.Corrupt, Refusal(Game).Problem);
    }

    [Fact]
    public void A_template_file_whose_name_does_not_match_its_template_is_refused()
    {
        var file = Directory.EnumerateFiles(Path.Combine(Game, ProjectFormat.TemplatesFolder)).First();
        File.Move(file, Path.Combine(Game, ProjectFormat.TemplatesFolder, "0190000000007000800000000000ffff.json"));

        Assert.Equal(LoadProblem.Corrupt, Refusal(Game).Problem);
    }

    [Fact]
    public void A_set_whose_template_is_missing_is_refused()
    {
        File.Delete(Path.Combine(Game, ProjectFormat.TemplatesFolder, "01900000000070008000000000000031.json"));

        Assert.Equal(LoadProblem.BreaksRules, Refusal(Game).Problem);
    }

    [Fact]
    public void Files_that_read_fine_but_break_the_rules_are_refused()
    {
        Rewrite(ProjectFormat.SchemaFile, s => s.Replace("\"Unit\",", "\"Creature\",", StringComparison.Ordinal));

        var refused = Refusal(Game);

        Assert.Equal(LoadProblem.BreaksRules, refused.Problem);
        Assert.Contains("Unit", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_truncated_file_gives_a_clear_refusal_and_nothing_else()
    {
        // Cut every file at many points: whatever is left, opening fails with a ProjectLoadException.
        var files = Directory.EnumerateFiles(Game, "*.json", SearchOption.AllDirectories).ToList();
        var random = new Random(3);
        foreach (var file in files)
        {
            var original = File.ReadAllBytes(file);
            for (var i = 0; i < 25; i++)
            {
                File.WriteAllBytes(file, original[..random.Next(original.Length - 2)]);
                var error = Record.Exception(() => ProjectFolder.Open(Game));
                Assert.True(error is ProjectLoadException, $"{Path.GetFileName(file)} cut short gave {error?.GetType().Name ?? "no error"}.");
            }

            File.WriteAllBytes(file, original);
        }
    }

    [Fact]
    public void A_refused_folder_is_left_untouched()
    {
        Rewrite(ProjectFormat.SchemaFile, s => s[..20]);
        var before = RoundTripTests.Snapshot(Game);

        Refusal(Game);

        Assert.Equal(before, RoundTripTests.Snapshot(Game));
    }

    private static ProjectLoadException Refusal(string folder) => Assert.Throws<ProjectLoadException>(() => ProjectFolder.Open(folder));

    private void Rewrite(string file, Func<string, string> change)
    {
        var path = Path.Combine(Game, file);
        File.WriteAllText(path, change(File.ReadAllText(path, Encoding.UTF8)), new UTF8Encoding(false));
    }
}
