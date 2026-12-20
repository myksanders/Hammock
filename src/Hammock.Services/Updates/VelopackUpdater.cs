using Velopack;
using Velopack.Sources;

namespace Hammock.Services.Updates;

/// <summary>
/// Updates Hammock with Velopack from the releases on GitHub (ADR 0024). Each release carries a package for every
/// system (its own channel: <c>win</c>, <c>osx</c>, <c>linux</c>), so each copy finds the one for its system.
/// </summary>
public sealed class VelopackUpdater : IAppUpdater
{
    /// <summary>Where Hammock's releases are published. The repository is public, so no sign-in is needed.</summary>
    public const string ReleasesRepository = "https://github.com/myksanders/hammock";

    private readonly UpdateManager _manager;

    public VelopackUpdater()
        : this(new GithubSource(ReleasesRepository, accessToken: null, prerelease: false))
    {
    }

    /// <summary>An updater reading another feed, such as a folder of packages (<c>SimpleFileSource</c>).</summary>
    public VelopackUpdater(IUpdateSource source) => _manager = new UpdateManager(source);

    /// <summary>
    /// Lets Velopack do its part when the installer or an update starts Hammock (shortcuts on install, clean-up on
    /// uninstall, applying an update downloaded last time). Must run first thing in <c>Main</c>; it may quit the
    /// process when Hammock was only started to do one of those jobs. Does nothing for a copy that wasn't installed.
    /// </summary>
    public static void RunInstallerHooks(string[] arguments) => VelopackApp.Build().SetArgs(arguments).Run();

    public bool CanUpdate => _manager.IsInstalled;

    public string? CurrentVersion => _manager.CurrentVersion?.ToString();

    public async Task<AppUpdate?> CheckAsync(CancellationToken cancellation)
    {
        if (!CanUpdate)
        {
            return null;
        }

        cancellation.ThrowIfCancellationRequested();
        var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return info is null ? null : new Update(info);
    }

    public Task DownloadAsync(AppUpdate update, Action<int> progress, CancellationToken cancellation) =>
        _manager.DownloadUpdatesAsync(Of(update).Info, progress, cancellation);

    public void RestartInto(AppUpdate update, IReadOnlyList<string> arguments) =>
        _manager.ApplyUpdatesAndRestart(Of(update).Info.TargetFullRelease, [.. arguments]);

    private static Update Of(AppUpdate update) =>
        update as Update ?? throw new ArgumentException("The update didn't come from this updater.", nameof(update));

    private sealed class Update(UpdateInfo info) : AppUpdate(info.TargetFullRelease.Version.ToString())
    {
        public UpdateInfo Info { get; } = info;
    }
}
