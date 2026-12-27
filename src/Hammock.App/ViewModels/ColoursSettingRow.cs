using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>A colour on the gradient bar, as it looks on screen.</summary>
internal readonly record struct BarColour(double Place, Color Colour);

/// <summary>
/// More colours: the gradient bar on the panel's side. The bar turns pointer gestures into these calls; a drag is one
/// undo step. The two ends are the node's own colours, set in their own rows or by a wire. A row of colours for copies has no
/// ends, and shows as bands while its colours are used one by one.
/// </summary>
internal sealed partial class ColoursSettingRow : NodeSettingRow
{
    private ColourRow _row;
    private bool _isBanded;
    private TemplateChange? _change;

    // While dragging: the colour in hand, and the row without it.
    private PlacedColour? _held;
    private ValueList<PlacedColour> _rest;

    public ColoursSettingRow(NodeEditorViewModel owner, LookNode node, string name, ColourRow row, bool isBanded = false)
        : base(owner, node, name)
    {
        (_row, _isBanded) = (row, isBanded);
    }

    /// <summary>Whether the bar has marks of its own at its ends, which stay where they are.</summary>
    public bool HasEnds => _row.HasEnds;

    /// <summary>The colours side by side, when that is how they are used; none when they run into each other.</summary>
    public IReadOnlyList<(double From, double To, Color Colour)> Bands =>
        _isBanded ? [.. _row.Bands().Select(b => (b.From, b.To, ColourBrushes.ToColor(b.Colour, Owner.Current)))] : [];

    /// <summary>What the bar is for, while no colour is chosen.</summary>
    public string Hint => _isBanded ? Strings.Nodes_RowHint : Strings.Nodes_BarHint;

    /// <summary>The colours between the ends, for the bar's marks.</summary>
    public IReadOnlyList<BarColour> Marks => [.. _row.Between.Select(Shown)];

    /// <summary>Every colour of the bar, ends included.</summary>
    public IReadOnlyList<BarColour> All => [.. _row.All.Select(Shown)];

    /// <summary>The colour whose place and colour show under the bar; -1 for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(HasHint), nameof(Brush), nameof(Description), nameof(PlaceText))]
    private int _selected = -1;

    public bool HasSelected => Chosen is not null;

    /// <summary>Whether to say how the bar is used, in place of a colour's own settings.</summary>
    public bool HasHint => !HasSelected;

    private PlacedColour? Chosen => Selected >= 0 && Selected < _row.Between.Count ? _row.Between[Selected] : null;

    public IBrush? Brush => Chosen is { } c ? ColourBrushes.For(c.Colour, Owner.Current) : null;

    public string? Description => Chosen is { } c ? ColourText.Format(c.Colour, Owner.Current, Wording.Culture) : null;

    /// <summary>The chosen colour's place, in percent from the start.</summary>
    public string PlaceText
    {
        get => Chosen is { } c ? (c.Place * 100).ToString("0.#", Wording.Culture) : "";
        set
        {
            if (Chosen is { } c && double.TryParse(value, NumberStyles.Float, Wording.Culture, out var percent) && value != PlaceText)
            {
                var (row, at) = ColourRow.Put(_row.Between.RemoveAt(Selected), c with { Place = percent / 100 });
                Put(row, at);
            }
        }
    }

    public override string Key => $"colours/{Node.Id}/{Name}/{_isBanded}/{_row}";

    public override bool CanShow(NodeSettingRow now) => IsSameSetting(now);

    public override void Show(NodeSettingRow now)
    {
        var (row, isBanded) = (((ColoursSettingRow)now)._row, ((ColoursSettingRow)now)._isBanded);
        if (row != _row || isBanded != _isBanded)
        {
            (_row, _isBanded) = (row, isBanded);
            if (Selected >= _row.Between.Count)
            {
                Selected = -1;
            }

            Tell();
        }
    }

    // --- The bar's gestures ---

    /// <summary>Picks up colour <paramref name="index"/> to move it.</summary>
    public void Hold(int index)
    {
        Selected = index;
        if (Chosen is { } held)
        {
            _held = held;
            _rest = _row.Between.RemoveAt(index);
        }
    }

    /// <summary>Adds a colour at <paramref name="place"/>, the one the bar has there, and picks it up.</summary>
    public void Add(double place)
    {
        var (row, at) = _row.Adding(place, Owner.Current);
        _held = row[at];
        _rest = row.RemoveAt(at);
        Preview(row, at);
    }

    /// <summary>Shows the held colour at <paramref name="place"/>, or taken away when dragged off the bar (null).</summary>
    public void Move(double? place)
    {
        if (_held is not { } held)
        {
            return;
        }

        if (place is { } to)
        {
            var (row, at) = ColourRow.Put(_rest, held with { Place = to });
            Preview(row, at);
        }
        else if (_row.HasEnds || !_rest.IsEmpty)
        {
            Preview(_rest, -1);
        }
    }

    /// <summary>Lets go: what the drag did becomes one undo step.</summary>
    public void Release()
    {
        _held = null;
        _change?.Finish();
        _change?.Dispose();
        _change = null;
    }

    /// <summary>Puts the colour back where the drag began.</summary>
    public void Cancel()
    {
        _held = null;
        _change?.Dispose();
        _change = null;
        Selected = -1;
    }

    public void Nudge(double by)
    {
        if (Chosen is { } c)
        {
            var (row, at) = ColourRow.Put(_row.Between.RemoveAt(Selected), c with { Place = c.Place + by });
            Put(row, at);
        }
    }

    [RelayCommand]
    private void Remove()
    {
        if (HasSelected && _row.CanRemove)
        {
            Put(_row.Between.RemoveAt(Selected), -1);
        }
    }

    [RelayCommand]
    private async Task PickAsync()
    {
        if (Chosen is { } before && await Owner.PickColourAsync(before.Colour) is { } picked && Chosen is { } now && now.Place == before.Place)
        {
            Put(_row.Between.SetItem(Selected, now with { Colour = picked }), Selected);
        }
    }

    // A row with none is the setting's default, which files leave out.
    private static ColoursSetting? Setting(ValueList<PlacedColour> row) => row.IsEmpty ? null : new ColoursSetting(row);

    private void Put(ValueList<PlacedColour> row, int selected)
    {
        Set(Setting(row));
        Selected = selected;
        Tell();
    }

    private void Preview(ValueList<PlacedColour> row, int selected)
    {
        _change ??= Owner.BeginSetting();
        if (_change is { } change)
        {
            Owner.ShowSetting(change, Node.Id, Name, Setting(row));
        }

        Selected = selected;
        Tell();
    }

    private BarColour Shown(PlacedColour c) => new(c.Place, ColourBrushes.ToColor(c.Colour, Owner.Current));

    private void Tell()
    {
        OnPropertyChanged(nameof(Marks));
        OnPropertyChanged(nameof(All));
        OnPropertyChanged(nameof(Bands));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(HasHint));
        OnPropertyChanged(nameof(Brush));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(PlaceText));
    }
}
