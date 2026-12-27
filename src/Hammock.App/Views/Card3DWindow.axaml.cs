using Avalonia.Controls;
using Avalonia.Input;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The window with a card in 3D (<see cref="Card3DViewModel"/>).</summary>
internal sealed partial class Card3DWindow : Window
{
    // A press of an arrow key turns the card by as much as a short drag.
    private const double KeyTurn = 0.035;

    public Card3DWindow()
    {
        InitializeComponent();
        Space.TurnedOver += (_, _) => Model?.TurnOverCommand.Execute(null);
        Space.DetailChanged += (_, pixels) => Model?.Faces.SetDetail(pixels);
    }

    private Card3DViewModel? Model => DataContext as Card3DViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is { } model)
        {
            model.Moved += (_, _) => Space.Wake();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Model is not { } model)
        {
            return;
        }

        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: model.Nudge(-KeyTurn, 0); break;
            case Key.Right: model.Nudge(KeyTurn, 0); break;
            case Key.Up: model.Nudge(0, -KeyTurn); break;
            case Key.Down: model.Nudge(0, KeyTurn); break;
            case Key.Space: model.TurnOverCommand.Execute(null); break;
            case Key.Home: model.StraightenCommand.Execute(null); break;
            case Key.Escape: Close(); break;
            default: e.Handled = false; break;
        }
    }
}
