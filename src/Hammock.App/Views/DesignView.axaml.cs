using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.ViewModels;
using Hammock.Services.Design;

namespace Hammock.App.Views;

/// <summary>
/// The Design mode's panels. The keys follow Illustrator (decision J): V, M, L and F choose tools, arrows nudge
/// by a point (ten with Shift), Ctrl+G groups, Ctrl+] and Ctrl+[ arrange, Ctrl+0 fits the card.
/// </summary>
internal sealed partial class DesignView : UserControl
{
    private const double Nudge = 1;
    private const double BigNudge = 10;

    public DesignView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        foreach (var box in new[] { NameBox, XBox, YBox, WidthBox, HeightBox, RotationBox, OpacityBox })
        {
            box.LostFocus += (_, _) => Model?.CommitProperties();
            box.KeyDown += OnPropertyKey;
        }

        Canvas.PointerPressed += (_, _) => Canvas.Focus();
    }

    private DesignViewModel? Model => DataContext as DesignViewModel;

    private bool _showingSelection;

    /// <summary>Fits the card in the canvas whenever a different template opens.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is { } model)
        {
            model.SelectedLayers.CollectionChanged += (_, _) => ShowSelection(model);
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(DesignViewModel.Session))
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(Canvas.FitCard, Avalonia.Threading.DispatcherPriority.Background);
                }
            };
        }
    }

    private void OnZoomFit(object? sender, RoutedEventArgs e) => Canvas.FitCard();

    private void OnLayerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_showingSelection)
        {
            Model?.SelectLayers(LayerList.SelectedItems?.OfType<LayerRow>().Select(r => r.Id) ?? []);
        }
    }

    /// <summary>Highlights the rows of the layers selected on the canvas.</summary>
    private void ShowSelection(DesignViewModel model)
    {
        _showingSelection = true;
        try
        {
            LayerList.Selection.Clear();
            foreach (var row in model.SelectedLayers)
            {
                LayerList.Selection.Select(model.Layers.IndexOf(row));
            }
        }
        finally
        {
            _showingSelection = false;
        }
    }

    private void OnPropertyKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Model?.CommitProperties();
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // Typing in a box is typing, not shortcuts.
        if (Model is not { } model || e.Source is TextBox || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var step = shift ? BigNudge : Nudge;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.V when !ctrl: model.UseToolCommand.Execute(DesignTool.Select); break;
            case Key.M when !ctrl: model.UseToolCommand.Execute(DesignTool.Rectangle); break;
            case Key.L when !ctrl: model.UseToolCommand.Execute(DesignTool.Ellipse); break;
            case Key.F when !ctrl: model.UseToolCommand.Execute(DesignTool.ArtFrame); break;
            case Key.Delete or Key.Back: model.DeleteSelectionCommand.Execute(null); break;
            case Key.Left: model.Nudge(-step, 0); break;
            case Key.Right: model.Nudge(step, 0); break;
            case Key.Up: model.Nudge(0, -step); break;
            case Key.Down: model.Nudge(0, step); break;
            case Key.Escape: model.CancelDrag(); break;
            case Key.G when ctrl && shift: model.UngroupCommand.Execute(null); break;
            case Key.G when ctrl: model.GroupCommand.Execute(null); break;
            case Key.OemCloseBrackets when ctrl && shift: model.BringToFrontCommand.Execute(null); break;
            case Key.OemCloseBrackets when ctrl: model.BringForwardCommand.Execute(null); break;
            case Key.OemOpenBrackets when ctrl && shift: model.SendToBackCommand.Execute(null); break;
            case Key.OemOpenBrackets when ctrl: model.SendBackwardCommand.Execute(null); break;
            case Key.A when ctrl: model.SelectAllCommand.Execute(null); break;
            case Key.D0 or Key.NumPad0 when ctrl: Canvas.FitCard(); break;
            case Key.OemPlus or Key.Add when ctrl: Canvas.ZoomBy(1.25); break;
            case Key.OemMinus or Key.Subtract when ctrl: Canvas.ZoomBy(0.8); break;
            default: e.Handled = false; break;
        }
    }
}
