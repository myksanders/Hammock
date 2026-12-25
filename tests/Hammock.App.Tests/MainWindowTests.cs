using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;
public sealed class MainWindowTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Opens_with_its_title_and_the_no_project_message_from_resources()
    {
        var window = new MainWindow { DataContext = new MainWindowViewModel(new FakeDialogs(), new RecentProjects(_temp.Sub("recent.json"))) };
        window.Show();

        Assert.Equal(Strings.AppTitle, window.Title);
        Assert.Equal(Strings.NoProjectHeading, window.FindControl<TextBlock>("EmptyHeading")?.Text);
        Assert.False(window.FindControl<Border>("ProofLabel")!.IsVisible); // it once showed as an empty box
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task An_open_project_shows_a_grid_column_for_each_field_and_a_row_for_each_card()
    {
        var path = ProjectOnDisk.Sample(_temp, cards: 4);
        var vm = new MainWindowViewModel(new FakeDialogs(), new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();

        await vm.OpenAsync(path);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var grid = window.GetVisualDescendants().OfType<DataGrid>().Single();
        // The first column holds the mark for text that doesn't fit, and has no heading.
        Assert.Equal([null, "Name", "Cost", "Type", "Keywords", "Rules", "Rare"], grid.Columns.Select(c => c.Header as string));
        Assert.Equal(4, grid.ItemsSource!.Cast<object>().Count());
        Assert.Equal(Wording.Format(Strings.WindowTitle, "Sample game"), window.Title);
        await CloseAsync(window);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
