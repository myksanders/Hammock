using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Services.Preferences;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

public sealed class UpdatesTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeUpdater _updater = new();

    public void Dispose() => _temp.Dispose();

    private MainWindowViewModel NewMain(PreferencesStore? preferences = null) =>
        new(new FakeDialogs(), new RecentProjects(_temp.Sub("recent.json")), preferences: preferences, updater: _updater);

    [AvaloniaFact]
    public async Task The_check_at_start_stays_quiet_when_Hammock_is_up_to_date()
    {
        await using var main = NewMain();

        await main.CheckForUpdatesOnStartAsync();

        Assert.Equal(1, _updater.Checks);
        Assert.False(main.Updates.IsVisible);
    }

    [AvaloniaFact]
    public async Task The_check_at_start_stays_quiet_when_it_fails()
    {
        _updater.CheckFails = new HttpRequestException("offline");
        await using var main = NewMain();

        await main.CheckForUpdatesOnStartAsync();

        Assert.False(main.Updates.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_newer_version_found_at_start_is_offered_with_one_button()
    {
        _updater.Newer = "0.6.0";
        await using var main = NewMain();

        await main.CheckForUpdatesOnStartAsync();

        Assert.True(main.Updates.IsVisible);
        Assert.True(main.Updates.CanInstall);
        Assert.Equal(Wording.Format(Strings.Update_Available, "0.6.0", "0.5.0"), main.Updates.Text);
    }

    [AvaloniaFact]
    public async Task No_check_at_start_when_the_person_turned_it_off()
    {
        var preferences = new PreferencesStore(null);
        preferences.Set(preferences.Current with { CheckForUpdates = false });
        await using var main = NewMain(preferences);

        await main.CheckForUpdatesOnStartAsync();

        Assert.Equal(0, _updater.Checks);
    }

    [AvaloniaFact]
    public async Task Checking_from_the_help_menu_always_answers()
    {
        await using var main = NewMain();

        await main.Updates.CheckCommand.ExecuteAsync(null);

        Assert.True(main.Updates.IsVisible);
        Assert.Equal(Wording.Format(Strings.Update_UpToDate, "0.5.0"), main.Updates.Text);

        main.Updates.DismissCommand.Execute(null);
        Assert.False(main.Updates.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_copy_that_was_not_installed_explains_how_to_get_updates()
    {
        _updater.CanUpdate = false;
        await using var main = NewMain();

        await main.CheckForUpdatesOnStartAsync();
        Assert.False(main.Updates.IsVisible);

        await main.Updates.CheckCommand.ExecuteAsync(null);
        Assert.True(main.Updates.IsVisible);
        Assert.Equal(Strings.Update_Unavailable, main.Updates.Text);
        Assert.False(main.Updates.CanInstall);
    }

    [AvaloniaFact]
    public async Task Updating_saves_and_closes_the_project_then_restarts_into_it()
    {
        _updater.Newer = "0.6.0";
        await using var main = NewMain();
        var folder = ProjectOnDisk.Sample(_temp);
        await main.OpenAsync(folder);
        main.Project!.Grid.Rows[0][main.Project.Document.Current.Schema.FindByName("Cost")!.Id.ToString()] = "7";
        await main.CheckForUpdatesOnStartAsync();

        await main.Updates.InstallCommand.ExecuteAsync(null);

        Assert.Equal([folder], _updater.RestartedWith);
        Assert.False(main.HasProject);
        var reopened = ProjectSession.Open(folder, TimeProvider.System);
        await using (reopened)
        {
            Assert.Contains(reopened.Document.Current.Cards.Values, c => c.Get(reopened.Document.Current.Schema.FindByName("Cost")!.Id) is Hammock.Model.NumberValue { Number: 7 });
        }
    }

    [AvaloniaFact]
    public async Task Updating_with_no_project_open_restarts_to_the_start_page()
    {
        _updater.Newer = "0.6.0";
        await using var main = NewMain();
        await main.CheckForUpdatesOnStartAsync();

        await main.Updates.InstallCommand.ExecuteAsync(null);

        Assert.Equal([], _updater.RestartedWith);
    }

    [AvaloniaFact]
    public async Task A_failed_download_says_so_and_offers_the_update_again()
    {
        _updater.Newer = "0.6.0";
        _updater.DownloadFails = new IOException("The disk is full.");
        await using var main = NewMain();
        await main.CheckForUpdatesOnStartAsync();

        await main.Updates.InstallCommand.ExecuteAsync(null);

        Assert.Null(_updater.RestartedWith);
        Assert.True(main.Updates.CanInstall);
        Assert.Equal(Wording.Format(Strings.Update_DownloadFailed, "The disk is full."), main.Updates.Text);
    }

    [AvaloniaFact]
    public async Task The_window_shows_the_update_bar_and_its_button()
    {
        _updater.Newer = "0.6.0";
        var main = NewMain();
        var window = new MainWindow { DataContext = main };
        window.Show();
        Assert.False(window.FindControl<Border>("UpdateBar")!.IsVisible);

        await main.CheckForUpdatesOnStartAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(window.FindControl<Border>("UpdateBar")!.IsVisible);
        Assert.True(window.FindControl<Button>("InstallUpdateButton")!.IsVisible);
        Assert.Equal(main.Updates.Text, window.FindControl<TextBlock>("UpdateText")!.Text);
        await main.DisposeAsync();
        window.Close();
    }
}
