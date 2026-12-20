using Hammock.Services.Updates;

namespace Hammock.Tests.Shared;

/// <summary>An updater that answers what a test tells it to, and remembers what it was asked to do.</summary>
internal sealed class FakeUpdater : IAppUpdater
{
    public bool CanUpdate { get; set; } = true;

    public string? CurrentVersion { get; set; } = "0.5.0";

    /// <summary>The newer version the next check finds; null for none.</summary>
    public string? Newer { get; set; }

    /// <summary>Thrown by the next check, if set.</summary>
    public Exception? CheckFails { get; set; }

    /// <summary>Thrown by the next download, if set.</summary>
    public Exception? DownloadFails { get; set; }

    /// <summary>When set, a check waits for this before answering.</summary>
    public TaskCompletionSource? CheckGate { get; set; }

    /// <summary>The progress a download reports, in order.</summary>
    public int[] DownloadSteps { get; set; } = [25, 50, 100];

    public int Checks { get; private set; }

    public AppUpdate? Downloaded { get; private set; }

    /// <summary>The arguments of the restart into an update, once one has been asked for.</summary>
    public IReadOnlyList<string>? RestartedWith { get; private set; }

    public async Task<AppUpdate?> CheckAsync(CancellationToken cancellation)
    {
        Checks++;
        if (CheckGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellation);
        }

        if (CheckFails is { } e)
        {
            throw e;
        }

        return Newer is { } v ? new Update(v) : null;
    }

    public async Task DownloadAsync(AppUpdate update, Action<int> progress, CancellationToken cancellation)
    {
        await Task.Yield();
        if (DownloadFails is { } e)
        {
            throw e;
        }

        // From another thread, as Velopack reports.
        await Task.Run(() => Array.ForEach(DownloadSteps, progress), cancellation);
        Downloaded = update;
    }

    public void RestartInto(AppUpdate update, IReadOnlyList<string> arguments)
    {
        Assert.Same(Downloaded, update);
        RestartedWith = arguments;
    }

    private sealed class Update(string version) : AppUpdate(version);
}
