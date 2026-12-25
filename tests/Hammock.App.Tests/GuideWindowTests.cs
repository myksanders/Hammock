using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Services.Design;
using Hammock.Services.Help;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Help: the guide window, and F1 opening it at whatever the pointer is on (ADR 0053).</summary>
public sealed partial class GuideWindowTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    [GeneratedRegex("Help\\.Topic=\"([^\"{]+)\"|\"([a-z-]+\\.md(?:#[a-z0-9-]+)?)\"")]
    private static partial Regex Topic();

    [AvaloniaFact]
    public void The_guide_is_built_into_the_app_and_every_page_shows()
    {
        var (model, window) = Open();

        foreach (var page in GuideWindow.LoadGuide().Pages)
        {
            model.Go(new GuideLink(page.Id));
            window.UpdateLayout();
            Assert.Equal(page.Title, model.Page.Title);
            Assert.Equal(page.Blocks.Count, View(window).Children.Count);
        }

        Assert.NotEmpty(window.GetVisualDescendants().OfType<ListBoxItem>());
        window.Close();
    }

    [AvaloniaFact]
    public void Every_place_the_app_opens_the_guide_at_is_there()
    {
        var source = Path.Combine(Repo.Root, "src", "Hammock.App");
        var topics = Directory.GetFiles(Path.Combine(source, "Views"), "*.axaml").Append(Path.Combine(source, "ViewModels", "DesignViewModel.cs"))
            .SelectMany(file => Topic().Matches(File.ReadAllText(file)))
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
            .Distinct().ToList();
        var guide = GuideWindow.LoadGuide();

        Assert.True(topics.Count > 25);
        Assert.All(topics, t => Assert.True(guide.Has(GuideLink.Parse(t)), t));
    }

    [AvaloniaFact]
    public void Going_to_a_section_scrolls_to_it_and_back_returns()
    {
        var (model, window) = Open();
        var scroller = window.FindControl<ScrollViewer>("Scroller")!;

        model.Go(GuideLink.Parse("printing.md#proof-colours"));

        Assert.True(scroller.Offset.Y > 0);
        Assert.Equal("Proof colours", model.SelectedRow?.Text);
        model.Go(GuideLink.Parse("shortcuts.md"));
        Assert.Equal(0, scroller.Offset.Y);
        model.BackCommand.Execute(null);
        Assert.Equal("printing", model.Page.Id);
        Assert.True(scroller.Offset.Y > 0);
        model.BackCommand.Execute(null);
        Assert.False(model.BackCommand.CanExecute(null));
        model.ForwardCommand.Execute(null);
        Assert.Equal(GuideLink.Parse("printing.md#proof-colours"), model.Place);
        window.Close();
    }

    [AvaloniaFact]
    public void Choosing_in_the_contents_opens_it_and_a_heading_inside_a_section_marks_the_section()
    {
        var (model, window) = Open();

        model.SelectedRow = model.Rows.Single(r => r.Link.Page == "designing-templates");
        Assert.Equal("designing-templates", model.Page.Id);
        model.SelectedRow = model.Rows.Single(r => r.Text == "Text frames");
        Assert.Equal("text-frames", model.Place.Anchor);
        model.Go(GuideLink.Parse("designing-templates.md#swatches"));

        Assert.Equal("The panels", model.SelectedRow?.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_link_follows_it()
    {
        var (model, window) = Open();
        var text = View(window).GetVisualDescendants().OfType<GuideText>().First(t => t.Inlines!.Text!.Contains("Getting started", StringComparison.Ordinal));
        var at = text.Inlines!.Text!.IndexOf("Getting started", StringComparison.Ordinal) + 2;
        var spot = text.TranslatePoint(text.TextLayout.HitTestTextPosition(at).Center, window)!.Value;

        window.MouseMove(spot);
        window.MouseDown(spot, MouseButton.Left);
        window.MouseUp(spot, MouseButton.Left);

        Assert.Equal("getting-started", model.Page.Id);
        window.Close();
    }

    [AvaloniaFact]
    public void Searching_lists_what_it_finds_and_escape_clears_then_closes()
    {
        var (model, window) = Open();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        model.Query = "scissors";
        Assert.True(model.IsSearching);
        model.SelectedFound = model.Found[0];
        Assert.Equal(model.Found[0].Match.Link, model.Place);
        model.Query = "nonsenseword";
        Assert.True(model.NothingFound);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(model.HasQuery);
        Assert.False(closed);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task F1_opens_the_guide_at_what_the_pointer_is_on()
    {
        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        Help.Listen(window, _dialogs.ShowGuide);
        window.Show();
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        vm.Mode = 1;
        _dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Point("Layers");
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        var canvas = window.GetVisualDescendants().OfType<CardCanvas>().First(c => c.IsEffectivelyVisible);
        window.MouseMove(canvas.TranslatePoint(new Point(60, 60), window)!.Value);
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        vm.Project.Design.UseToolCommand.Execute(DesignTool.Pen);
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);

        Assert.Equal(
            ["getting-started.md", "designing-templates.md#layers", "designing-templates.md#tools", "designing-templates.md#the-pen-and-direct-selection"],
            _dialogs.Guide);
        await vm.DisposeAsync();
        window.Close();

        void Point(string header)
        {
            var panel = window.GetVisualDescendants().OfType<HammockPanel>().Single(p => p.IsEffectivelyVisible && p.Header as string == header);
            window.MouseMove(panel.TranslatePoint(new Point(panel.Bounds.Width / 2, panel.Bounds.Height / 2), window)!.Value);
        }
    }

    [AvaloniaFact]
    public void The_guide_opens_once_beside_the_window_and_moves_to_each_place_asked_for()
    {
        var main = new MainWindow();
        main.Show();
        var dialogs = new Dialogs(main);

        dialogs.ShowGuide("printing.md#preflight");
        var guide = Assert.IsType<GuideWindow>(Assert.Single(main.OwnedWindows));
        dialogs.ShowGuide("shortcuts.md");
        dialogs.ShowGuide(null);

        Assert.Same(guide, Assert.Single(main.OwnedWindows));
        Assert.Equal("shortcuts", ((GuideViewModel)guide.DataContext!).Page.Id);
        guide.Close();
        dialogs.ShowGuide(null);
        Assert.NotSame(guide, Assert.Single(main.OwnedWindows));
        main.Close();
    }

    [AvaloniaFact]
    public async Task The_crash_log_menu_shows_its_folder_or_says_there_is_none()
    {
        var log = _temp.Sub("crash.log");
        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(_temp.Sub("recent.json")), crashLog: log);

        await vm.ShowCrashLogCommand.ExecuteAsync(null);
        Assert.Equal(Strings.CrashLog_None, vm.Message);
        Assert.Empty(_dialogs.ShownFolders);

        await File.WriteAllTextAsync(log, "--- a crash", TestContext.Current.CancellationToken);
        await vm.ShowCrashLogCommand.ExecuteAsync(null);
        Assert.Equal([Path.GetDirectoryName(log)!], _dialogs.ShownFolders);
        await vm.DisposeAsync();
    }

    private static GuidePageView View(GuideWindow window) => window.FindControl<GuidePageView>("PageView")!;

    private static (GuideViewModel Model, GuideWindow Window) Open()
    {
        var model = new GuideViewModel(GuideWindow.LoadGuide());
        var window = new GuideWindow { DataContext = model };
        window.Show();
        return (model, window);
    }
}
