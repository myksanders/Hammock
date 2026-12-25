using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>A card in the set gallery: its thumbnail, once drawn, and its label.</summary>
internal sealed partial class GalleryItem(CardId id, string label) : ObservableObject
{
    public CardId Id { get; } = id;

    [ObservableProperty]
    private string _label = label;

    [ObservableProperty]
    private Bitmap? _thumbnail;

    /// <summary>Whether some of the card's text doesn't fit its frame.</summary>
    [ObservableProperty]
    private bool _overset;
}

/// <summary>
/// The set gallery beside the grid in Cards mode (the lead's choice, 2026-12-20): every card of the grid, in the grid's
/// order and filter, drawn with its template and kept up to date as cards, templates, pictures and fonts change.
/// Choosing a thumbnail selects its card in the grid, and the grid's selection shows here.
/// </summary>
internal sealed partial class GalleryViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private readonly Dictionary<CardId, GalleryItem> _items = [];
    private bool _syncing;

    public GalleryViewModel(ProjectViewModel project, IDialogs dialogs, SynchronizationContext ui)
    {
        _project = project;
        _dialogs = dialogs;
        Thumbnails = new SetThumbnails(project, ui);
        Thumbnails.Ready += OnReady;
        Thumbnails.Width = PixelWidth(Size);
    }

    /// <summary>Draws the cards in the background.</summary>
    public SetThumbnails Thumbnails { get; }

    public ObservableCollection<GalleryItem> Items { get; } = [];

    /// <summary>How wide thumbnails show, in screen units.</summary>
    [ObservableProperty]
    private double _size = 150;

    [ObservableProperty]
    private GalleryItem? _selected;

    /// <summary>The set has cards but no template to draw them with yet.</summary>
    [ObservableProperty]
    private bool _needsTemplate;

    /// <summary>Shows a card large in a window of its own, where its text can be edited in place (a double-click).</summary>
    [RelayCommand]
    private Task OpenAsync(GalleryItem? item) =>
        item is null ? Task.CompletedTask : _dialogs.ShowCardAsync(new CardWindowViewModel(_project, item.Id, [.. Items.Select(i => i.Id)]));

    /// <summary>Opens the template the selected card is drawn with.</summary>
    [RelayCommand]
    private void OpenInDesign() => _project.OpenInDesignCommand.Execute(null);

    partial void OnSizeChanged(double value)
    {
        Thumbnails.Width = PixelWidth(value);
        Refresh();
    }

    partial void OnSelectedChanged(GalleryItem? value)
    {
        if (!_syncing && value is not null && !_project.Grid.Selection.SequenceEqual([value.Id]))
        {
            _project.Grid.Select([value.Id]);
        }
    }

    /// <summary>Follows the grid: its cards and their order, and the cards drawn afresh when their look changed.</summary>
    public void Refresh()
    {
        var rows = _project.Grid.Rows;
        var ids = rows.Select(r => r.Id).ToList();
        if (!ids.SequenceEqual(Items.Select(i => i.Id)))
        {
            Items.Clear();
            var keep = new Dictionary<CardId, GalleryItem>();
            foreach (var row in rows)
            {
                var item = _items.GetValueOrDefault(row.Id) ?? new GalleryItem(row.Id, "");
                keep[row.Id] = item;
                Items.Add(item);
            }

            _items.Clear();
            foreach (var (id, item) in keep)
            {
                _items[id] = item;
            }
        }

        foreach (var row in rows)
        {
            _items[row.Id].Label = _project.CardLabel(row.Card);
            _items[row.Id].Overset = _project.TextChecks.Overset(row.Id).Count > 0;
        }

        var set = _project.SelectedSet is { } s ? _project.Document.Current.FindSet(s.Id) : null;
        NeedsTemplate = Items.Count > 0 && set is not null && set.Template is null && set.TemplateRules.IsEmpty;
        Thumbnails.Update(ids);
        SyncSelection();
    }

    /// <summary>The card's overset text came or went.</summary>
    public void MarkOverset(CardId card)
    {
        if (_items.TryGetValue(card, out var item))
        {
            item.Overset = _project.TextChecks.Overset(card).Count > 0;
        }
    }

    /// <summary>Pictures or fonts changed: every card is drawn again.</summary>
    public void SourcesChanged()
    {
        Thumbnails.SourcesChanged();
        Refresh();
    }

    /// <summary>Shows the grid's selection: its card when one is selected.</summary>
    public void SyncSelection()
    {
        _syncing = true;
        try
        {
            Selected = _project.Grid.Selection is [var only] ? _items.GetValueOrDefault(only) : null;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Stops drawing thumbnails; ends once the one being drawn is finished (<see cref="SetThumbnails.StopAsync"/>).</summary>
    public Task StopAsync() => Thumbnails.StopAsync();

    public void Dispose()
    {
        Thumbnails.Ready -= OnReady;
        Thumbnails.Dispose();
    }

    // Twice the width on screen, so thumbnails stay sharp on high-density displays.
    private static int PixelWidth(double size) => (int)Math.Round(size * 2);

    private void OnReady(object? sender, CardId card)
    {
        if (_items.TryGetValue(card, out var item))
        {
            item.Thumbnail = Thumbnails.Get(card);
        }
    }
}
