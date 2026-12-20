using Hammock.Services.Updates;
using Hammock.Tests.Shared;
using Microsoft.Extensions.Time.Testing;

namespace Hammock.Services.Tests.Updates;

public sealed class AppUpdatesTests
{
    private readonly FakeUpdater _updater = new();

    [Fact]
    public async Task A_copy_that_was_not_installed_cannot_update_and_does_not_ask()
    {
        _updater.CanUpdate = false;
        var updates = new AppUpdates(_updater);

        await updates.CheckAsync();

        Assert.Equal(UpdateState.Unavailable, updates.State);
        Assert.Equal(0, _updater.Checks);
    }

    [Fact]
    public async Task A_newer_version_becomes_available()
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        var states = new List<UpdateState>();
        updates.Changed += (_, _) => states.Add(updates.State);

        await updates.CheckAsync();

        Assert.Equal([UpdateState.Checking, UpdateState.Available], states);
        Assert.Equal("0.6.0", updates.Update?.Version);
    }

    [Fact]
    public async Task No_newer_version_means_up_to_date()
    {
        var updates = new AppUpdates(_updater);

        await updates.CheckAsync();

        Assert.Equal(UpdateState.UpToDate, updates.State);
        Assert.Null(updates.Update);
    }

    [Fact]
    public async Task A_failed_check_is_told_not_thrown()
    {
        _updater.CheckFails = new HttpRequestException("No route to host.");
        var updates = new AppUpdates(_updater);

        await updates.CheckAsync();

        Assert.Equal(UpdateState.CheckFailed, updates.State);
        Assert.Equal("No route to host.", updates.Problem);
    }

    [Fact]
    public async Task A_check_that_takes_too_long_fails()
    {
        var time = new FakeTimeProvider();
        _updater.CheckGate = new TaskCompletionSource();
        var updates = new AppUpdates(_updater, time);

        var check = updates.CheckAsync();
        Assert.Equal(UpdateState.Checking, updates.State);
        time.Advance(AppUpdates.CheckTimeout);
        await check;

        Assert.Equal(UpdateState.CheckFailed, updates.State);
        Assert.Null(updates.Problem);
    }

    [Fact]
    public void Downloading_reports_progress_on_its_own_thread_and_ends_ready() => UiThread.Run(async () =>
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();
        var thread = Environment.CurrentManagedThreadId;
        var seen = new List<int>();
        updates.Changed += (_, _) =>
        {
            Assert.Equal(thread, Environment.CurrentManagedThreadId);
            seen.Add(updates.Progress);
        };

        var ready = await updates.DownloadAsync();

        Assert.True(ready);
        Assert.Equal(UpdateState.Ready, updates.State);
        Assert.Equal(100, updates.Progress);
        Assert.Contains(50, seen);
        Assert.Same(updates.Update, _updater.Downloaded);
    });

    [Fact]
    public void A_failed_download_leaves_the_update_to_try_again() => UiThread.Run(async () =>
    {
        _updater.Newer = "0.6.0";
        _updater.DownloadFails = new IOException("The disk is full.");
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();

        Assert.False(await updates.DownloadAsync());
        Assert.Equal(UpdateState.DownloadFailed, updates.State);
        Assert.Equal("The disk is full.", updates.Problem);

        _updater.DownloadFails = null;
        Assert.True(await updates.DownloadAsync());
    });

    [Fact]
    public void Restarting_starts_the_new_version_with_the_arguments() => UiThread.Run(async () =>
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();
        await updates.DownloadAsync();

        updates.RestartIntoUpdate(["/projects/my game"]);

        Assert.Equal(["/projects/my game"], _updater.RestartedWith);
    });

    [Fact]
    public async Task There_is_no_restart_before_the_update_is_downloaded()
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();

        Assert.Throws<InvalidOperationException>(() => updates.RestartIntoUpdate([]));
        Assert.Null(_updater.RestartedWith);
    }

    [Fact]
    public async Task Later_puts_the_news_aside()
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();

        updates.Dismiss();

        Assert.Equal(UpdateState.Idle, updates.State);
    }

    [Fact]
    public void A_downloaded_update_stays_ready_when_put_aside() => UiThread.Run(async () =>
    {
        _updater.Newer = "0.6.0";
        var updates = new AppUpdates(_updater);
        await updates.CheckAsync();
        await updates.DownloadAsync();

        updates.Dismiss();
        await updates.CheckAsync();

        Assert.Equal(UpdateState.Ready, updates.State);
        Assert.Equal(1, _updater.Checks);
    });
}
