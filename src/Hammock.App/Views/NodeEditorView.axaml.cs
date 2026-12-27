using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.Controls;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>
/// The node panel under the design canvas: the graph, the Add node search, and the selected node's settings. Typed
/// values take effect on Enter, on leaving the box, or as a number box steps or is dragged.
/// </summary>
internal sealed partial class NodeEditorView : UserControl
{
    private Avalonia.Point _addAt;

    public NodeEditorView()
    {
        InitializeComponent();
        Graph.AddNodeRequested += (_, e) => OpenAddNode(e.Panel, e.Wire);
        Graph.HelpRequested += (_, e) => OpenHelp(e);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(NumberBox.SteppedEvent, (_, e) => Push(e.Source));
        ChoiceList.DoubleTapped += (_, _) => AddChosen();
    }

    private NodeEditorViewModel? Model => DataContext as NodeEditorViewModel;

    private void OpenHelp(NodeHelpRequestedEventArgs e)
    {
        if (Model?.HelpFor(e.Node) is { } help)
        {
            HelpPopup.IsOpen = false;
            HelpCard.DataContext = help;
            HelpPopup.PlacementRect = e.Mark;
            HelpPopup.IsOpen = true;
        }
    }

    private void OpenAddNode(Avalonia.Point panel, WireStart? wire = null)
    {
        if (Model is not { HasGraph: true } model)
        {
            return;
        }

        // A node put before another sits to its left, so its output is where the wire was let go.
        _addAt = wire is { FromOutput: false } ? panel.WithX(panel.X - NodeLayout.Width) : panel;
        if (wire is null)
        {
            model.StartAdding();
        }
        else
        {
            model.StartAdding(wire);
        }

        AddNodePopup.IsOpen = true;
        SearchBox.Focus();
    }

    private void OnAddNodeClick(object? sender, RoutedEventArgs e) =>
        OpenAddNode(Graph.ToPanel(new Avalonia.Point(Graph.Bounds.Width / 3, Graph.Bounds.Height / 3)));

    private void OnFrameAllClick(object? sender, RoutedEventArgs e) => Graph.FrameAll();

    // The picture chooser that is open, to close once a picture is chosen.
    private (FlyoutBase Flyout, AssetSettingRow Row)? _pictures;

    // The button opens its flyout itself, after this.
    private void OnChoosePictureClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Flyout: { } flyout, DataContext: AssetSettingRow row })
        {
            row.Open();
            _pictures = (flyout, row);
        }
    }

    private void OnPicturesClosed(object? sender, EventArgs e)
    {
        _pictures?.Row.Close();
        _pictures = null;
    }

    private void OnPictureClick(object? sender, RoutedEventArgs e)
    {
        if (_pictures is { } open && sender is Button { DataContext: AssetTile tile })
        {
            open.Flyout.Hide();
            open.Row.Choose(tile);
        }
    }

    private async void OnAddPictureClick(object? sender, RoutedEventArgs e)
    {
        if (_pictures is { } open)
        {
            open.Flyout.Hide();
            await open.Row.ChooseFileAsync();
        }
    }

    // The words a text setting knows, as a menu under its button; the one it has is ticked.
    private void OnWordsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TextSettingRow row } button)
        {
            var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
            foreach (var word in row.Words)
            {
                var item = new MenuItem { Header = word, ToggleType = MenuItemToggleType.Radio, IsChecked = string.Equals(word, row.Text.Trim(), StringComparison.OrdinalIgnoreCase) };
                item.Click += (_, _) => row.Text = word;
                menu.Items.Add(item);
            }

            menu.ShowAt(button);
        }
    }

    private void AddChosen()
    {
        if (Model is { Chosen: { } choice } model)
        {
            AddNodePopup.IsOpen = false;
            model.Add(choice, _addAt);
            Graph.Focus();
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (AddNodePopup.IsOpen && Model is { } model)
        {
            // In the search: arrows walk the list, Enter adds, Escape closes.
            var index = model.Chosen is { } c ? model.ShownChoices.IndexOf(c) : -1;
            switch (e.Key)
            {
                case Key.Down when model.ShownChoices.Count > 0:
                    model.Chosen = model.ShownChoices[Math.Min(index + 1, model.ShownChoices.Count - 1)];
                    e.Handled = true;
                    return;
                case Key.Up when model.ShownChoices.Count > 0:
                    model.Chosen = model.ShownChoices[Math.Max(index - 1, 0)];
                    e.Handled = true;
                    return;
                case Key.Enter or Key.Return:
                    AddChosen();
                    e.Handled = true;
                    return;
                case Key.Escape:
                    AddNodePopup.IsOpen = false;
                    Graph.Focus();
                    e.Handled = true;
                    return;
            }
        }

        if (e.Key is Key.Enter or Key.Return && e.Source is TextBox box)
        {
            Push(box);
            e.Handled = true;
        }
    }

    // A typed value takes effect now, not only when the box loses focus.
    private static void Push(object? source)
    {
        if (source is TextBox box)
        {
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
    }
}
