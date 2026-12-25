using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Services.Layouts;
using Hammock.Services.Looks;
using Hammock.Services.Preferences;
using Hammock.Services.Projects;
using Hammock.Services.Updates;

namespace Hammock.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var main = new MainWindowViewModel(
                new Dialogs(window),
                new RecentProjects(SettingsFile("recent-projects.json")),
                preferences: new PreferencesStore(SettingsFile("preferences.json")),
                updater: new VelopackUpdater(),
                recipes: new RecipeLibrary(SettingsFile("recipes")),
                crashLog: CrashLog.File,
                layouts: new LayoutLibrary(SettingsFile("layouts"), ShippedLayouts.Read));
            window.DataContext = main;
            desktop.MainWindow = window;

            // Looks for a newer Hammock in the background once the window is up; it only speaks up if it finds one.
            window.Opened += async (_, _) => await main.CheckForUpdatesOnStartAsync();

            // "Hammock <project folder>" opens that project (and is what "Open with" will use).
            if (desktop.Args is [var folder])
            {
                window.Opened += async (_, _) => await main.OpenAsync(folder);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// A file in Hammock's settings folder (e.g. %APPDATA%\Hammock on Windows). The system settings folder is
    /// created if it doesn't exist yet; on the rare system with none, the temporary folder stands in.
    /// </summary>
    internal static string SettingsFile(string name)
    {
        var settings = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create);
        return Path.Combine(settings.Length > 0 ? settings : Path.GetTempPath(), "Hammock", name);
    }
}
