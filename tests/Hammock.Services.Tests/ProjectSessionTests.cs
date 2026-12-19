using Hammock.Model;
using Hammock.Persistence;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

public sealed class ProjectSessionTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_new_project_can_be_edited_closed_and_opened_again()
    {
        var session = ProjectSession.Create(_temp.Sub("game"), " My game ", "Core set");
        var card = session.Commands.AddCard(session.Document.Current.Sets[0].Id);
        await session.DisposeAsync();

        await using var reopened = ProjectSession.Open(_temp.Sub("game"));

        Assert.Equal("My game", reopened.Document.Current.Name);
        Assert.True(reopened.Document.Current.Cards.ContainsKey(card));
        Assert.False(reopened.Document.CanUndo); // undo history lasts for the session
    }

    [Fact]
    public void Opening_a_folder_that_is_not_a_project_explains_why() =>
        Assert.Equal(OpenProblem.NotAProject, Assert.Throws<ProjectOpenException>(() => ProjectSession.Open(_temp.Path)).Problem);

    [Fact]
    public void Every_reason_a_folder_cannot_be_opened_has_a_matching_open_problem() =>
        Assert.Equal(Enum.GetNames<LoadProblem>(), Enum.GetNames<OpenProblem>());

    [Fact]
    public async Task Opening_a_damaged_project_names_the_damaged_file()
    {
        await ProjectSession.Create(_temp.Sub("game"), "Game", "Core set").DisposeAsync();
        File.WriteAllText(Path.Combine(_temp.Sub("game"), "schema.json"), "{ not json");

        var e = Assert.Throws<ProjectOpenException>(() => ProjectSession.Open(_temp.Sub("game")));

        Assert.Equal(OpenProblem.Corrupt, e.Problem);
        Assert.Equal("schema.json", e.File);
        Assert.IsType<ProjectLoadException>(e.InnerException);
    }

    [Fact]
    public void Recent_projects_refuse_a_relative_file_path() =>
        Assert.Throws<ArgumentException>(() => new RecentProjects(Path.Combine("Hammock", "recent.json")));

    [Fact]
    public void Recent_projects_keep_the_newest_first_without_repeats_and_survive_a_restart()
    {
        var file = _temp.Sub("settings/recent.json");
        var recent = new RecentProjects(file);
        var now = DateTimeOffset.UnixEpoch;

        recent.Add(_temp.Sub("a"), "A", now);
        recent.Add(_temp.Sub("b"), "B", now);
        recent.Add(_temp.Sub("a"), "A", now);

        Assert.Equal(["A", "B"], new RecentProjects(file).Items.Select(p => p.Name));
    }

    [Fact]
    public void The_recent_list_holds_at_most_ten()
    {
        var recent = new RecentProjects(_temp.Sub("recent.json"));
        for (var i = 0; i < 15; i++)
        {
            recent.Add(_temp.Sub($"p{i}"), $"P{i}", DateTimeOffset.UnixEpoch);
        }

        Assert.Equal(RecentProjects.MaxCount, recent.Items.Count);
        Assert.Equal("P14", recent.Items[0].Name);
    }

    [Fact]
    public void A_damaged_recent_list_is_simply_empty()
    {
        File.WriteAllText(_temp.Sub("recent.json"), "{ not json");

        Assert.Empty(new RecentProjects(_temp.Sub("recent.json")).Items);
    }
}
