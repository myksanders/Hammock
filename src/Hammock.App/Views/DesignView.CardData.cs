using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;

namespace Hammock.App.Views;

/// <summary>
/// The Card data panel's gestures (ADR 0027): a field dragged onto a layer (on the card or in the layers panel)
/// opens a menu of what it can do there; dropped on an empty part of the card it makes a text frame showing it; a
/// click adds it to the selected text frame. The Text panel's field button puts a field where the cursor is.
/// </summary>
internal sealed partial class DesignView
{
    private CardDataRow? _pressedField;
    private Point _fieldPressedAt;
    private bool _draggingField;

    private void WireCardData()
    {
        FieldList.AddHandler(PointerPressedEvent, OnFieldPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        FieldList.AddHandler(PointerMovedEvent, OnFieldMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        FieldList.AddHandler(PointerReleasedEvent, OnFieldReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        FieldList.AddHandler(PointerCaptureLostEvent, (_, _) => EndFieldDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        InsertFieldButton.Click += (_, _) => ShowInsertFieldMenu();
    }

    private void OnFieldPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        _pressedField = point.Properties.IsLeftButtonPressed ? (e.Source as Control)?.DataContext as CardDataRow : null;
        _fieldPressedAt = point.Position;
    }

    private void OnFieldMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedField is null)
        {
            return;
        }

        var at = e.GetPosition(this);
        if (!_draggingField && (Math.Abs(at.X - _fieldPressedAt.X) >= DragThreshold || Math.Abs(at.Y - _fieldPressedAt.Y) >= DragThreshold))
        {
            _draggingField = true;
            e.Pointer.Capture(FieldList);
            FieldList.Cursor = new Cursor(StandardCursorType.DragCopy);
        }

        e.Handled |= _draggingField;
    }

    private void OnFieldReleased(object? sender, PointerReleasedEventArgs e)
    {
        var field = _pressedField;
        var dragged = _draggingField;
        EndFieldDrag();
        if (field is null || Model is not { } model)
        {
            return;
        }

        if (!dragged)
        {
            model.CardData.InsertCommand.Execute(field);
            return;
        }

        e.Pointer.Capture(null);
        e.Handled = true;
        DropField(model, field.Id, e);
    }

    private void EndFieldDrag()
    {
        _pressedField = null;
        _draggingField = false;
        FieldList.Cursor = null;
    }

    /// <summary>Works out what the field was dropped on, and offers what it can do there.</summary>
    private void DropField(DesignViewModel model, FieldId field, PointerEventArgs e)
    {
        if (model.Session is not { } session)
        {
            return;
        }

        IReadOnlyList<FieldAction> uses;
        var onList = e.GetPosition(LayerList);
        var onCanvas = e.GetPosition(Canvas);
        if (new Rect(LayerList.Bounds.Size).Contains(onList))
        {
            if (DropAt(onList) is not { } drop)
            {
                return;
            }

            uses = model.CardData.UsesOn(drop.Row.Id, field, default);
        }
        else if (new Rect(Canvas.Bounds.Size).Contains(onCanvas))
        {
            var at = Canvas.ToCard(onCanvas);
            uses = model.CardData.UsesOn(LayerGeometry.HitTestDeep(session.Template, at), field, at);
        }
        else
        {
            return;
        }

        // On an empty part of the card there is only one thing to do: do it.
        if (uses is [{ Command: { } only, Children.Count: 0 }])
        {
            only.Execute(null);
            return;
        }

        var menu = new ContextMenu { Placement = PlacementMode.Pointer, ItemsSource = uses.Select(MenuItemFor).ToList() };
        menu.Open(Canvas);
    }

    private static MenuItem MenuItemFor(FieldAction use) => new()
    {
        Header = use.Label,
        Command = use.Command,
        IsEnabled = use.Command is not null || use.Children.Count > 0,
        ItemsSource = use.Children.Count > 0 ? use.Children.Select(MenuItemFor).ToList() : null,
    };

    /// <summary>The Text panel's field button: a menu of the fields; the chosen one goes where the cursor was in the words.</summary>
    private void ShowInsertFieldMenu()
    {
        if (Model is not { } model)
        {
            return;
        }

        var menu = new ContextMenu
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            ItemsSource = model.CardData.Fields.Select(f => new MenuItem
            {
                Header = f.Name,
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => InsertIntoWords(model.CardData.Placeholder(f.Id))),
            }).ToList(),
        };
        menu.Open(InsertFieldButton);
    }

    private void InsertIntoWords(string placeholder)
    {
        var text = WordsBox.Text ?? "";
        var start = Math.Clamp(Math.Min(WordsBox.SelectionStart, WordsBox.SelectionEnd), 0, text.Length);
        var end = Math.Clamp(Math.Max(WordsBox.SelectionStart, WordsBox.SelectionEnd), 0, text.Length);
        if (start == end)
        {
            start = end = Math.Clamp(WordsBox.CaretIndex, 0, text.Length);
        }

        WordsBox.Text = string.Concat(text.AsSpan(0, start), placeholder, text.AsSpan(end));
        WordsBox.CaretIndex = start + placeholder.Length;
        Model?.Text.CommitWords();
    }
}
