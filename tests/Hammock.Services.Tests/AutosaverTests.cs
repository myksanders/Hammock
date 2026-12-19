using Hammock.Model;
using Hammock.Model.Tests.Editing;
using Hammock.Persistence;
using Hammock.Tests.Shared;
using Microsoft.Extensions.Time.Testing;

namespace Hammock.Services.Tests;

// Document edits must stay on the thread that created the document, so each test makes all its edits before
// its first await.
public sealed class AutosaverTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Sample _s = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly Autosaver _saver;

    public AutosaverTests()
    {
        var folder = ProjectFolder.Create(_temp.Sub("game"), _s.Document.Current);
        _saver = new Autosaver(_s.Document, folder, _clock);
    }

    private Project OnDisk => ProjectFolder.Open(_temp.Sub("game")).Saved;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_change_is_saved_a_moment_after_editing_pauses()
    {
        Rename("Goblin");

        _clock.Advance(TimeSpan.FromMilliseconds(900));
        await _saver.WhenIdleAsync();
        Assert.Equal(SaveState.Pending, _saver.State);
        Assert.NotEqual("Goblin", NameOnDisk());

        _clock.Advance(TimeSpan.FromMilliseconds(200));
        await _saver.WhenIdleAsync();
        Assert.Equal(SaveState.Saved, _saver.State);
        Assert.Equal("Goblin", NameOnDisk());
    }

    [Fact]
    public async Task Continuous_editing_is_still_saved_every_ten_seconds()
    {
        var saves = 0;
        _saver.StateChanged += (_, state) => saves += state == SaveState.Saving ? 1 : 0;

        for (var i = 0; i < 21; i++)
        {
            Rename($"Goblin {i}");
            _clock.Advance(TimeSpan.FromMilliseconds(500)); // never a one-second pause
        }

        await _saver.WhenIdleAsync();
        Assert.Equal(1, saves);
        Assert.StartsWith("Goblin ", NameOnDisk(), StringComparison.Ordinal);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await _saver.WhenIdleAsync();
        Assert.Equal("Goblin 20", NameOnDisk());
    }

    [Fact]
    public async Task Flushing_saves_immediately()
    {
        Rename("Goblin");

        await _saver.FlushAsync();

        Assert.Equal("Goblin", NameOnDisk());
        Assert.Equal(SaveState.Saved, _saver.State);
    }

    [Fact]
    public async Task Undoing_back_to_the_saved_version_writes_nothing()
    {
        var saves = 0;
        _saver.StateChanged += (_, state) => saves += state == SaveState.Saving ? 1 : 0;
        Rename("Goblin");
        _s.Document.Undo();

        _clock.Advance(TimeSpan.FromSeconds(2));
        await _saver.WhenIdleAsync();

        Assert.Equal(0, saves);
        Assert.Equal(SaveState.Saved, _saver.State);
    }

    [Fact]
    public async Task A_failed_save_is_reported_and_the_changes_are_kept()
    {
        Exception? reported = null;
        _saver.SaveFailed += (_, e) => reported = e;
        Directory.Delete(_temp.Sub("game"), recursive: true);
        Rename("Goblin");

        await _saver.FlushAsync();

        Assert.NotNull(reported);
        Assert.Equal(SaveState.Failed, _saver.State);
        Assert.Equal("Goblin", Name(_s.Document.Current));
    }

    [Fact]
    public async Task Disposing_saves_what_is_unsaved_and_stops_listening()
    {
        Rename("Goblin");

        await _saver.DisposeAsync();

        Assert.Equal("Goblin", NameOnDisk());
    }

    private void Rename(string name) =>
        _s.Document.Edit("Rename card", t => t.SetValue(_s.CardIds[0], _s.Name.Id, new TextValue(name)));

    private string? Name(Project p) => (p.Cards[_s.CardIds[0]].Get(_s.Name.Id) as TextValue)?.Text;

    private string? NameOnDisk() => Name(OnDisk);
}
