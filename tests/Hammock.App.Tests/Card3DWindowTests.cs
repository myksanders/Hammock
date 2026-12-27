using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Hammock.App.Controls;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering.Space;
using Hammock.Services.Design;
using Hammock.Services.Preferences;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>View > Card in 3D (ADR 0064): what the window shows and follows.</summary>
public sealed class Card3DWindowTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task It_shows_the_current_card_and_follows_the_one_chosen_in_Cards()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Control);
        var card = Assert.Single(dialogs.In3D);
        await DrawnAsync(card);
        Assert.False(card.CannotShow);
        Assert.Equal(project.Design.Drawing!.Size, card.Body!.Size);

        var other = project.Grid.Rows[2].Id;
        project.Grid.Select([other]);
        Assert.Equal(Wording.Format(Strings.Card3D_TitleOf, project.CardLabel(project.Document.Current.Cards[other])), card.Title);

        // Asked for again, it is the same window that comes to the front.
        project.ShowIn3DCommand.Execute(null);
        Assert.Same(card, Assert.Single(dialogs.In3D));
        await CloseAsync(window);
        Assert.Empty(dialogs.In3D);
    }

    [AvaloniaFact]
    public async Task It_is_drawn_again_for_every_change_and_only_the_side_that_changed()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var front = project.Document.Current.Templates.Values.Single().Id;
        project.Session.Templates.NewBack(front, "Back");
        project.ShowIn3DCommand.Execute(null);
        var card = Assert.Single(dialogs.In3D);
        await DrawnAsync(card);
        var before = card.Body!;

        project.Design.Session!.SetFinish(LayerFinish.Foil, true);
        await DrawnAsync(card);
        Assert.NotSame(before.Front, card.Body!.Front);
        Assert.Same(before.Back, card.Body.Back);

        // What the card is made of belongs to the project.
        var stock = project.Document.Current.Finishes;
        project.Session.Templates.SetFinishes(stock with { Corners = Length.Millimetre(5), Thickness = Length.Millimetre(1) });
        await DrawnAsync(card);
        Assert.Equal((Length.Millimetre(5), Length.Millimetre(1)), (card.Body.Corners, card.Body.Thickness));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Opened_from_a_cards_own_window_it_follows_that_window()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var ids = project.Gallery.Items.Select(i => i.Id).ToList();
        using (var large = new CardWindowViewModel(project, ids[1], ids))
        {
            large.ShowIn3DCommand.Execute(null);
            var card = Assert.Single(dialogs.In3D);
            Assert.True(card.IsOfCardWindow);
            Assert.Equal(Wording.Format(Strings.Card3D_TitleOf, large.Label), card.Title);

            large.NextCommand.Execute(null);
            Assert.Equal(Wording.Format(Strings.Card3D_TitleOf, project.CardLabel(project.Document.Current.Cards[ids[2]])), card.Title);

            // The current card has a window of its own.
            project.ShowIn3DCommand.Execute(null);
            Assert.Equal(2, dialogs.In3D.Count);
        }

        await CloseAsync(window);
        Assert.Empty(dialogs.In3D);
    }

    [AvaloniaFact]
    public async Task Without_a_template_it_says_so()
    {
        var (window, vm, dialogs) = await OpenAsync(template: false);
        vm.Project!.ShowIn3DCommand.Execute(null);

        var card = Assert.Single(dialogs.In3D);
        Assert.True(card.CannotShow);
        Assert.Null(card.Body);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Each_lighting_keeps_its_light_where_it_was_put_and_the_last_one_comes_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        project.ShowIn3DCommand.Execute(null);
        var card = dialogs.In3D[0];
        Assert.True(card.IsStudio);
        card.Light = new LightAngle(0.5, 0.5);
        card.LightWithCommand.Execute(CardLighting.Lamp);
        Assert.True(card.IsLamp && !card.IsStudio);
        Assert.Equal(CardView.LightOf(CardLighting.Lamp), card.Light);
        card.LightWithCommand.Execute(CardLighting.Studio);
        Assert.Equal(new LightAngle(0.5, 0.5), card.Light);
        card.StraightenCommand.Execute(null);
        Assert.Equal(CardView.LightOf(CardLighting.Studio), card.Light);

        card.LightWithCommand.Execute(CardLighting.Window);
        await card.StopAsync();
        project.ShowIn3DCommand.Execute(null);
        Assert.True(Assert.Single(dialogs.In3D).IsWindow);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_window_is_dragged_turned_over_and_zoomed()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.Project!.ShowIn3DCommand.Execute(null);
        var card = dialogs.In3D[0];
        card.Sways = false;
        Assert.False(vm.Preferences.Current.CardSways);
        card.Motion.Place(default);
        var shown = new Card3DWindow { DataContext = card };
        shown.Show();
        var space = shown.FindControl<CardInSpace>("Space")!;
        var at = new Avalonia.Point(200, 200);

        shown.MouseDown(at, MouseButton.Left);
        shown.MouseMove(at + new Avalonia.Point(40, 60));
        Pass(space);
        Assert.True(card.Motion.Pose.Turn > 0.05 && card.Motion.Pose.Tip > 0.08);
        shown.MouseUp(at + new Avalonia.Point(40, 60), MouseButton.Left);

        var light = card.Light;
        shown.MouseDown(at, MouseButton.Right);
        shown.MouseMove(at + new Avalonia.Point(40, 0));
        shown.MouseUp(at + new Avalonia.Point(40, 0), MouseButton.Right);
        Assert.True(card.Light.Right > light.Right);
        Assert.Equal(light.Up, card.Light.Up);

        shown.MouseWheel(at, new Avalonia.Vector(0, 3));
        Pass(space);
        Assert.True(card.Motion.Zoom > 1.2);

        shown.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
        shown.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Pass(space, 4);
        Assert.True(card.Motion.Pose.ShowsBack);
        Assert.Equal(1, card.Motion.Zoom, 2);

        shown.Close();
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Which_way_dragging_tips_the_card_is_a_preference()
    {
        var (window, vm, dialogs) = await OpenAsync();
        vm.Project!.ShowIn3DCommand.Execute(null);
        var card = dialogs.In3D[0];
        Assert.False(card.Motion.TipsTheOtherWay);

        var preferences = new PreferencesViewModel(vm.Preferences) { TiltDrag = 1 };
        Assert.Equal(TiltDrag.AgainstPointer, vm.Preferences.Current.TiltDrag);
        Assert.True(card.Motion.TipsTheOtherWay);
        preferences.TiltDrag = 0;
        Assert.False(card.Motion.TipsTheOtherWay);
        await CloseAsync(window);
    }

    // The headless window has no clock of its own to draw by.
    private static void Pass(CardInSpace space, double seconds = 0.5)
    {
        for (var i = 0; i < seconds * 60; i++)
        {
            space.Motion!.Advance(1 / 60.0);
        }
    }

    private static async Task DrawnAsync(Card3DViewModel card)
    {
        for (var i = 0; i < 1000 && !(card.Faces.IsDone && card.Body is not null); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(card.Faces.IsDone, "The card should have been drawn by now.");
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm, FakeDialogs Dialogs)> OpenAsync(bool template = true)
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        if (template)
        {
            dialogs.Prompts.Enqueue("Frame");
            var design = vm.Project!.Design;
            await design.NewTemplateCommand.ExecuteAsync(null);
            design.UseToolCommand.Execute(DesignTool.Rectangle);
            design.Session!.Press(new PointD(20, 20), default, 1);
            design.Session.DragTo(new PointD(120, 180), default, 1);
            design.Session.Release();
        }

        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
