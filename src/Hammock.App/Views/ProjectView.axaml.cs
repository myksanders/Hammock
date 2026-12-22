using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Hammock.App.ViewModels;
using Hammock.Model;

namespace Hammock.App.Views;

/// <summary>The open project. The grid's columns follow the project's fields, so they are built here.</summary>
public sealed partial class ProjectView : UserControl
{
    private ProjectViewModel? _vm;
    private bool _selecting;

    public ProjectView()
    {
        InitializeComponent();
        CardGrid.SelectionChanged += OnGridSelectionChanged;
        CardGrid.Sorting += OnSorting;

        // A double-click on a thumbnail (or Enter on the chosen one) shows the card large, to read and edit its text.
        GalleryList.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Avalonia.StyledElement)?.DataContext is GalleryItem item)
            {
                _vm?.Gallery.OpenCommand.Execute(item);
                e.Handled = true;
            }
        };
        GalleryList.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && _vm?.Gallery.Selected is { } item)
            {
                _vm.Gallery.OpenCommand.Execute(item);
                e.Handled = true;
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.Grid.ColumnsChanged -= OnColumnsChanged;
            _vm.Grid.SelectRequested -= OnSelectRequested;
        }

        _vm = DataContext as ProjectViewModel;
        if (_vm is not null)
        {
            _vm.Grid.ColumnsChanged += OnColumnsChanged;
            _vm.Grid.SelectRequested += OnSelectRequested;
            BuildColumns();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            FilterBox.Focus();
            FilterBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.Source == FilterBox && _vm is { Grid.IsFiltered: true })
        {
            _vm.Grid.ClearFilter();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void OnColumnsChanged(object? sender, EventArgs e) => BuildColumns();

    private void BuildColumns()
    {
        CardGrid.Columns.Clear();
        if (_vm is null)
        {
            return;
        }

        CardGrid.Columns.Add(new DataGridTemplateColumn
        {
            CellTemplate = (IDataTemplate)Resources["OversetMark"]!,
            Width = new DataGridLength(28),
            CanUserSort = false,
            CanUserResize = false,
            IsReadOnly = true,
        });
        foreach (var field in _vm.Grid.Columns)
        {
            CardGrid.Columns.Add(new DataGridTextColumn
            {
                Header = field.Name,
                Tag = field.Id,
                Binding = new ReflectionBinding($"[{field.Id}]") { Mode = BindingMode.TwoWay },
                CanUserSort = true,
                Width = field.Type == FieldType.MultilineText ? new DataGridLength(260) : DataGridLength.Auto,
                MaxWidth = 400,
            });
        }
    }

    // Sorting is done by the view model, which knows how to order numbers, placeholders and empty cells.
    private void OnSorting(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (_vm is not null && e.Column.Tag is FieldId field)
        {
            _vm.Grid.SortBy(field);
        }
    }

    private void OnGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_selecting && _vm is not null)
        {
            _vm.Grid.SetSelection([.. CardGrid.SelectedItems.OfType<CardRow>().Select(r => r.Id)]);
        }
    }

    private void OnSelectRequested(object? sender, IReadOnlyList<CardId> cards)
    {
        _selecting = true;
        try
        {
            CardGrid.SelectedItems.Clear();
            foreach (var row in _vm!.Grid.Rows.Where(r => cards.Contains(r.Id)))
            {
                CardGrid.SelectedItems.Add(row);
            }

            if (CardGrid.SelectedItems.Count > 0)
            {
                CardGrid.ScrollIntoView(CardGrid.SelectedItems[0], null);
            }
        }
        finally
        {
            _selecting = false;
        }
    }
}
