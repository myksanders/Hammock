using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Services.Design;

namespace Hammock.App.Views;

/// <summary>
/// The layers panel's gestures (ADR 0027): rows drag to reorder, into and out of folders and groups; a double-click
/// or F2 renames a layer in its row. What a drop or a name does is the view model's; this only reads the pointer.
/// </summary>
internal sealed partial class DesignView
{
    private const double DragThreshold = 4;

    private LayerRow? _pressedRow;
    private Point _pressedAt;
    private bool _draggingRows;
    private bool _pressSelectsOnRelease;
    private (LayerRow Row, DropPlace Place)? _drop;

    private void WireLayerList()
    {
        // Tunnel, and handled events too: the list items take the press for selecting.
        LayerList.AddHandler(PointerPressedEvent, OnLayerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        LayerList.AddHandler(PointerMovedEvent, OnLayerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        LayerList.AddHandler(PointerReleasedEvent, OnLayerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        LayerList.AddHandler(PointerCaptureLostEvent, (_, _) => EndRowDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        LayerList.DoubleTapped += (_, e) =>
        {
            if (!InButton(e.Source) && RowOf(e.Source) is { IsRenaming: false } row)
            {
                row.BeginRename();
                e.Handled = true;
            }
        };

        // A symbol double-clicked: drawn ones open on the canvas, pictures ask for a file to replace them.
        SymbolList.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is SymbolRow symbol)
            {
                symbol.OpenCommand.Execute(null);
                e.Handled = true;
            }
        };

        // The name box in a row: Enter keeps the name, Esc puts the old one back, leaving it keeps it.
        LayerList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Source is TextBox { DataContext: LayerRow row } && e.Key is Key.Enter or Key.Escape)
            {
                row.EndRename(keep: e.Key == Key.Enter);
                LayerList.Focus();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        LayerList.AddHandler(LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox { DataContext: LayerRow row })
            {
                row.EndRename(keep: true);
            }
        });
    }

    static DesignView()
    {
        // A row's name box takes the focus, with its words selected, as soon as it shows.
        IsVisibleProperty.Changed.AddClassHandler<TextBox>((box, _) =>
        {
            if (box.IsVisible && box.Classes.Contains("rename"))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    box.Focus();
                    box.SelectAll();
                });
            }
        });
    }

    private void OnLayerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pressedRow = null;
        var point = e.GetCurrentPoint(LayerList);
        if (!point.Properties.IsLeftButtonPressed || InButton(e.Source) || e.Source is TextBox || RowOf(e.Source) is not { } row)
        {
            return;
        }

        _pressedRow = row;
        _pressedAt = point.Position;

        // Pressing one of several selected rows keeps them all selected, so they can be dragged together; a
        // click without a drag selects that row alone when the button comes up.
        _pressSelectsOnRelease = e.KeyModifiers == KeyModifiers.None && LayerList.SelectedItems?.Count > 1 && LayerList.SelectedItems.Contains(row);
        if (_pressSelectsOnRelease)
        {
            e.Handled = true;
        }
    }

    private void OnLayerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedRow is null || Model is null)
        {
            return;
        }

        var at = e.GetPosition(LayerList);
        if (!_draggingRows)
        {
            if (Math.Abs(at.Y - _pressedAt.Y) < DragThreshold && Math.Abs(at.X - _pressedAt.X) < DragThreshold)
            {
                return;
            }

            _draggingRows = true;
            _pressSelectsOnRelease = false;
            e.Pointer.Capture(LayerList);
        }

        _drop = DropAt(at);
        ShowDropMark();
        e.Handled = true;
    }

    private void OnLayerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var row = _pressedRow;
        var drop = _drop;
        var dragged = _draggingRows;
        var selectOnly = _pressSelectsOnRelease;
        EndRowDrag();
        if (row is null || Model is not { } model)
        {
            return;
        }

        if (dragged)
        {
            e.Pointer.Capture(null);
            e.Handled = true;
            if (drop is { } d)
            {
                var moving = LayerList.SelectedItems?.OfType<LayerRow>().Select(r => r.Id).ToList() ?? [];
                if (!moving.Contains(row.Id))
                {
                    moving = [row.Id];
                }

                model.MoveLayers(moving, d.Row.Id, d.Place);
            }
        }
        else if (selectOnly)
        {
            LayerList.SelectedItems?.Clear();
            LayerList.SelectedItem = row;
        }
    }

    private void EndRowDrag()
    {
        _pressedRow = null;
        _draggingRows = false;
        _pressSelectsOnRelease = false;
        _drop = null;
        DropLine.IsVisible = DropBox.IsVisible = false;
    }

    /// <summary>Where a drop at <paramref name="at"/> (in the list) would put the dragged rows: beside a row, or into a group or folder.</summary>
    private (LayerRow Row, DropPlace Place)? DropAt(Point at)
    {
        var items = LayerList.GetRealizedContainers().OfType<ListBoxItem>()
            .Select(item => (Item: item, Box: item.TranslatePoint(default, LayerList) is { } p ? new Rect(p, item.Bounds.Size) : default))
            .Where(x => x.Box.Height > 0 && x.Item.DataContext is LayerRow)
            .OrderBy(x => x.Box.Y)
            .ToList();
        if (items.Count == 0)
        {
            return null;
        }

        var (item, box) = items.FirstOrDefault(x => at.Y < x.Box.Bottom) is { Item: not null } found ? found : items[^1];
        var row = (LayerRow)item.DataContext!;
        var y = Math.Clamp((at.Y - box.Y) / box.Height, 0, 1);
        var place = row.IsContainer
            ? y < 0.25 ? DropPlace.Above : y > 0.75 && !row.IsExpanded ? DropPlace.Below : DropPlace.Into
            : y < 0.5 ? DropPlace.Above : DropPlace.Below;
        return (row, place);
    }

    private void ShowDropMark()
    {
        DropLine.IsVisible = DropBox.IsVisible = false;
        if (_drop is not { } drop || LayerList.ContainerFromItem(drop.Row) is not { } item || item.TranslatePoint(default, DropMarks) is not { } at)
        {
            return;
        }

        if (drop.Place == DropPlace.Into)
        {
            Avalonia.Controls.Canvas.SetLeft(DropBox, at.X);
            Avalonia.Controls.Canvas.SetTop(DropBox, at.Y);
            DropBox.Width = item.Bounds.Width;
            DropBox.Height = item.Bounds.Height;
            DropBox.IsVisible = true;
            return;
        }

        Avalonia.Controls.Canvas.SetLeft(DropLine, at.X + drop.Row.Indent);
        Avalonia.Controls.Canvas.SetTop(DropLine, (drop.Place == DropPlace.Above ? at.Y : at.Y + item.Bounds.Height) - 1);
        DropLine.Width = Math.Max(0, item.Bounds.Width - drop.Row.Indent);
        DropLine.IsVisible = true;
    }

    private static LayerRow? RowOf(object? source) => (source as Control)?.DataContext as LayerRow;

    private static bool InButton(object? source) =>
        source is Visual v && (v is Button || v.FindAncestorOfType<Button>() is not null);
}
