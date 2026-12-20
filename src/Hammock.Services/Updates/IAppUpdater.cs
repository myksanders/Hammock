namespace Hammock.Services.Updates;

/// <summary>A newer Hammock that can be downloaded. What it carries beyond its version is the updater's own.</summary>
public abstract class AppUpdate
{
    protected AppUpdate(string version) => Version = version;

    /// <summary>The new version, e.g. <c>0.6.0</c>.</summary>
    public string Version { get; }
}

/// <summary>
/// Finds, downloads and installs newer versions of Hammock (ADR 0024). <see cref="VelopackUpdater"/> is the real
/// one; tests use a stand-in.
/// </summary>
public interface IAppUpdater
{
    /// <summary>
    /// Whether this copy of Hammock can update itself: true when it was installed from a release's Setup file or
    /// portable package, false for a copy built by hand or run from the development tools.
    /// </summary>
    bool CanUpdate { get; }

    /// <summary>The running version, when it is known (it is for an installed copy).</summary>
    string? CurrentVersion { get; }

    /// <summary>Asks the release feed for a newer version; null when this one is the newest.</summary>
    Task<AppUpdate?> CheckAsync(CancellationToken cancellation);

    /// <summary>Downloads <paramref name="update"/>, reporting progress from 0 to 100 (on any thread).</summary>
    Task DownloadAsync(AppUpdate update, Action<int> progress, CancellationToken cancellation);

    /// <summary>
    /// Quits Hammock, installs the downloaded <paramref name="update"/> and starts the new version with
    /// <paramref name="arguments"/>. Everything worth keeping must be saved first: this does not return.
    /// </summary>
    void RestartInto(AppUpdate update, IReadOnlyList<string> arguments);
}

/// <summary>The updater for a copy of Hammock that can't update itself (and for tests that don't care).</summary>
public sealed class NoUpdater : IAppUpdater
{
    public static NoUpdater Instance { get; } = new();

    public bool CanUpdate => false;

    public string? CurrentVersion => null;

    public Task<AppUpdate?> CheckAsync(CancellationToken cancellation) => Task.FromResult<AppUpdate?>(null);

    public Task DownloadAsync(AppUpdate update, Action<int> progress, CancellationToken cancellation) =>
        throw new InvalidOperationException("This copy of Hammock can't update itself.");

    public void RestartInto(AppUpdate update, IReadOnlyList<string> arguments) =>
        throw new InvalidOperationException("This copy of Hammock can't update itself.");
}
