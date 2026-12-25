using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>
/// A swatch in the panel: its name, a chip of its colour, and the colour as text. It carries its own commands, so its
/// right-click menu, which opens outside the panel's visual tree, doesn't have to find the panel to reach them.
/// </summary>
internal sealed class SwatchRow(SwatchesViewModel owner, SwatchId id, string name, IBrush chip, string text)
{
    public SwatchId Id { get; } = id;

    public string Name { get; } = name;

    public IBrush Chip { get; } = chip;

    public string Text { get; } = text;

    public IRelayCommand ApplyCommand => field ??= owner.ApplyCommand.Bind(this);

    public IAsyncRelayCommand EditColourCommand => field ??= owner.EditColourCommand.Bind(this);

    public IAsyncRelayCommand RenameCommand => field ??= owner.RenameCommand.Bind(this);

    public IRelayCommand DeleteCommand => field ??= owner.DeleteCommand.Bind(this);
}

/// <summary>
/// The project's swatches. Clicking one gives the selected shapes its colour, as their fill or, with Outline
/// chosen, their outline; they then follow the swatch when it changes.
/// </summary>
internal sealed partial class SwatchesViewModel(DesignViewModel design, IDialogs dialogs) : ObservableObject
{
    private Project Current => design.Owner.Document.Current;

    private Services.Editing.SwatchCommands Commands => design.Owner.Session.Swatches;

    public ObservableCollection<SwatchRow> Swatches { get; } = [];

    /// <summary>Whether clicking a swatch colours outlines rather than fills.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToFill))]
    private bool _toOutline;

    public bool ToFill => !ToOutline;

    public bool IsEmpty => Swatches.Count == 0;

    public void Refresh()
    {
        var rows = Current.Swatches
            .Select(s => new SwatchRow(this, s.Id, s.Name, ColourBrushes.For(s.Colour, Current), ColourText.Format(s.Colour, Current, Wording.Culture)))
            .ToList();
        if (!rows.Select(r => (r.Id, r.Name, r.Text)).SequenceEqual(Swatches.Select(r => (r.Id, r.Name, r.Text))))
        {
            Swatches.Clear();
            foreach (var row in rows)
            {
                Swatches.Add(row);
            }

            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private void TargetFill() => ToOutline = false;

    [RelayCommand]
    private void TargetOutline() => ToOutline = true;

    [RelayCommand]
    private void Apply(SwatchRow row)
    {
        var colour = new SwatchColour(row.Id);
        if (ToOutline)
        {
            design.Appearance.ApplyOutline(colour);
        }
        else
        {
            // A swatch colours what's selected: shapes' fills and text frames' words.
            if (design.Session?.SelectedShapes.Count > 0)
            {
                design.Appearance.ApplyFill(colour);
            }

            if (design.Session?.SelectedText.Count > 0)
            {
                design.Text.ApplyColour(colour);
            }
        }
    }

    /// <summary>
    /// Makes a swatch of the first selected shape's colour (its fill, or outline with Outline chosen), and has
    /// that shape use it, so a colour picked once becomes shared.
    /// </summary>
    [RelayCommand]
    private async Task NewSwatchAsync()
    {
        var shape = design.Session?.SelectedShapes is [var first, ..] ? first : null;
        var text = design.Session?.SelectedText is [var frame, ..] ? frame : null;
        var paint = ToOutline ? LayerOutline.Of((Layer?)shape ?? text)?.Paint : shape?.Fill ?? (text is null ? null : new SolidPaint(text.Paragraphs[0].Style.Colour));
        Colour colour = paint is SolidPaint s ? s.Colour : NewShapes.Stroke.Paint is SolidPaint k ? k.Colour : RgbColour.Black;
        var name = await dialogs.PromptAsync(Strings.Swatch_NewTitle, Strings.Swatch_Name, Commands.FreeName(Strings.Swatch_DefaultName), CheckName(null));
        if (name is null)
        {
            return;
        }

        SwatchId? id = null;
        if (design.Owner.Try(() => id = Commands.Add(name, colour)) && id is { } created && paint is SolidPaint)
        {
            Apply(Swatches.First(r => r.Id == created));
        }
    }

    [RelayCommand]
    private async Task RenameAsync(SwatchRow row)
    {
        var name = await dialogs.PromptAsync(Strings.Swatch_RenameTitle, Strings.Swatch_Name, row.Name, CheckName(row.Id));
        if (name is not null)
        {
            design.Owner.Try(() => Commands.Rename(row.Id, name));
        }
    }

    /// <summary>Changes a swatch's colour in the colour picker; every layer using the swatch follows.</summary>
    [RelayCommand]
    private async Task EditColourAsync(SwatchRow row)
    {
        if (Current.FindSwatch(row.Id) is not { } swatch)
        {
            return;
        }

        // A swatch's colour can't itself be a swatch, so the picker offers none.
        var picker = new ColourPickerViewModel(design.Owner, dialogs, swatch.Colour, offerSwatches: false);
        if (await dialogs.PickColourAsync(picker) && picker.Colour is not SwatchColour)
        {
            design.Owner.Try(() => Commands.Recolour(row.Id, picker.Colour));
        }
    }

    [RelayCommand]
    private void Delete(SwatchRow row) => design.Owner.Try(() => Commands.Delete(row.Id));

    private Func<string, string?> CheckName(SwatchId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Name_Empty
        : Current.Swatches.Any(s => s.Id != renaming && string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Name_Taken
        : null;
}
