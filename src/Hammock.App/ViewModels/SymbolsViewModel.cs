using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Services.Editing;
using Hammock.Services.Graphics.Svg;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>
/// A symbol in the panel: a small picture of it, its name and what to type in card data to show it. It carries its own
/// commands, so its right-click menu, which opens outside the panel's visual tree, doesn't have to find the panel.
/// </summary>
internal sealed class SymbolRow(SymbolsViewModel owner, Symbol symbol, Bitmap? preview)
{
    public SymbolId Id => Symbol.Id;

    public Symbol Symbol { get; } = symbol;

    public string Name => Symbol.Name;

    /// <summary>What card data says to show it: its name in braces.</summary>
    public string Code => "{" + Symbol.Name + "}";

    public Bitmap? Preview { get; } = preview;

    public IAsyncRelayCommand RenameCommand => field ??= owner.RenameCommand.Bind(this);

    public IRelayCommand DeleteCommand => field ??= owner.DeleteCommand.Bind(this);

    /// <summary>Whether it is drawn (shapes, which can be edited on the canvas) rather than a picture from a file.</summary>
    public bool IsDrawn => Symbol.Art is DrawnArt;

    public bool IsPicture => !IsDrawn;

    /// <summary>Double-click: a drawn symbol opens on the canvas; a picture symbol asks for a file to replace it with.</summary>
    public IAsyncRelayCommand OpenCommand => field ??= owner.OpenCommand.Bind(this);
}

/// <summary>
/// The Symbols panel (ADR 0030): the project's symbols, which card text shows where it says <c>{Name}</c>. Symbols come
/// from picture and SVG files or from shapes on the card; the chosen one's placement, size and colour are set here.
/// </summary>
internal sealed partial class SymbolsViewModel(DesignViewModel design, IDialogs dialogs) : ObservableObject
{
    private const int PreviewPixels = 40;
    private int _picturesVersion;
    private int _shownVersion = -1;
    private bool _loading;

    private Project Current => design.Owner.Document.Current;

    private SymbolCommands Commands => design.Owner.Session.Symbols;

    private static CultureInfo Culture => Wording.Culture;

    public ObservableCollection<SymbolRow> Symbols { get; } = [];

    /// <summary>The ways a symbol can sit on the line, in <see cref="SymbolPlacement"/> order.</summary>
    public IReadOnlyList<string> Placements { get; } = [Strings.Symbols_OnBaseline, Strings.Symbols_Centred];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    private SymbolRow? _selected;

    public bool HasSelected => Selected is not null;

    public bool IsEmpty => Symbols.Count == 0;

    [ObservableProperty]
    private int _placementIndex;

    /// <summary>The chosen symbol's height in text, as a percentage of the text size.</summary>
    [ObservableProperty]
    private string _size = string.Empty;

    [ObservableProperty]
    private bool _tint;

    /// <summary>The project's pictures were read: draw the previews again.</summary>
    public void PicturesChanged()
    {
        _picturesVersion++;
        Refresh();
    }

    public void Refresh()
    {
        var symbols = Current.Symbols;
        if (_shownVersion != _picturesVersion || !symbols.SequenceEqual(Symbols.Select(r => r.Symbol)))
        {
            _shownVersion = _picturesVersion;
            var selected = Selected?.Id;
            Symbols.Clear();
            foreach (var symbol in symbols)
            {
                Symbols.Add(new SymbolRow(this, symbol, Preview(symbol)));
            }

            Selected = Symbols.FirstOrDefault(r => r.Id == selected);
            OnPropertyChanged(nameof(IsEmpty));
        }

        ShowSelected();
    }

    partial void OnSelectedChanged(SymbolRow? value) => ShowSelected();

    partial void OnPlacementIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < Placements.Count)
        {
            design.Owner.Try(() => Commands.SetPlacement(row.Id, (SymbolPlacement)value));
        }
    }

    partial void OnTintChanged(bool value)
    {
        if (!_loading && Selected is { } row)
        {
            design.Owner.Try(() => Commands.SetTint(row.Id, value));
        }
    }

    /// <summary>The size box was left or stepped: a percentage above zero sets the size, anything else is put back.</summary>
    public void CommitSize()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var number = Size.Trim().TrimEnd('%').Trim();
        if (decimal.TryParse(number, NumberStyles.Number, Culture, out var percent) && percent > 0)
        {
            design.Owner.Try(() => Commands.SetScale(row.Id, (double)percent / 100));
        }

        ShowSelected();
    }

    /// <summary>Asks for picture and SVG files and adds each as a symbol named after its file.</summary>
    [RelayCommand]
    private async Task AddFromFilesAsync()
    {
        foreach (var file in await dialogs.PickGraphicFilesAsync(Strings.Symbols_AddTitle))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var added = string.Equals(Path.GetExtension(file), ".svg", StringComparison.OrdinalIgnoreCase)
                ? await AddDrawingAsync(file, name)
                : ProjectAssets.IsAssetFile(file)
                    ? await AddPictureAsync(file, name)
                    : Fail(Wording.Format(Strings.Design_NotAGraphic, Path.GetFileName(file)));
            if (added is { } id)
            {
                Select(id);
            }
        }
    }

    /// <summary>Makes a symbol of the selected shapes, as they look on the card; the template keeps them.</summary>
    [RelayCommand]
    private async Task FromSelectionAsync()
    {
        if (design.Session is not { } session)
        {
            return;
        }

        var layers = session.Selection;
        if (!Commands.CanMakeFrom(session.TemplateId, layers))
        {
            design.Owner.ShowError(Strings.Symbols_CannotMake);
            return;
        }

        var wanted = layers is [var only] ? session.Template.FindLayer(only)!.Name : Strings.Symbols_DefaultName;
        var name = await dialogs.PromptAsync(Strings.Symbols_NewTitle, Strings.Symbols_Name, Commands.FreeName(wanted), CheckName(null));
        SymbolId? id = null;
        if (name is not null && design.Owner.Try(() => id = Commands.FromLayers(session.TemplateId, layers, name)) && id is { } made)
        {
            Select(made);
        }
    }

    [RelayCommand]
    private async Task RenameAsync(SymbolRow row)
    {
        var name = await dialogs.PromptAsync(Strings.Symbols_RenameTitle, Strings.Symbols_Name, row.Name, CheckName(row.Id));
        if (name is not null)
        {
            design.Owner.Try(() => Commands.Rename(row.Id, name));
        }
    }

    [RelayCommand]
    private void Delete(SymbolRow row) => design.Owner.Try(() => Commands.Delete(row.Id));

    /// <summary>
    /// A drawn symbol opens on the design canvas, alone, to be edited with every drawing tool (decision Q). A picture
    /// symbol can't be drawn on: it asks for a picture or SVG file to replace its art, keeping its name and settings.
    /// </summary>
    [RelayCommand]
    private async Task OpenAsync(SymbolRow row)
    {
        if (row.IsDrawn)
        {
            design.EditSymbol(row.Id);
            return;
        }

        if ((await dialogs.PickGraphicFilesAsync(Wording.Format(Strings.Symbols_ReplaceTitle, row.Name))) is not [var file, ..])
        {
            return;
        }

        _ = string.Equals(Path.GetExtension(file), ".svg", StringComparison.OrdinalIgnoreCase)
            ? await AddDrawingAsync(file, row.Name, replace: row.Id)
            : ProjectAssets.IsAssetFile(file)
                ? await AddPictureAsync(file, row.Name, replace: row.Id)
                : Fail(Wording.Format(Strings.Design_NotAGraphic, Path.GetFileName(file)));
        Select(row.Id);
    }

    private void Select(SymbolId id)
    {
        Refresh();
        Selected = Symbols.FirstOrDefault(r => r.Id == id);
    }

    private SymbolId? Fail(string message)
    {
        design.Owner.ShowError(message);
        return null;
    }

    // Adds the file as a new symbol, or, given <paramref name="replace"/>, puts it in place of that symbol's art.
    private async Task<SymbolId?> AddPictureAsync(string file, string name, SymbolId? replace = null)
    {
        var assets = design.Owner.Session.Assets;
        (string Asset, PictureInfo Info) added;
        try
        {
            // Read first, so a damaged file is never copied in.
            added = await Task.Run(() =>
            {
                var info = PictureFiles.Inspect(file);
                return (assets.Add(file)!, info);
            });
        }
        catch (Exception e) when (e is UnreadablePictureException or IOException or UnauthorizedAccessException)
        {
            return Fail(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
        }

        SymbolId? id = null;
        design.Owner.Try(() => id = replace is { } r
            ? Replaced(r, new PictureArt(added.Asset), added.Info.Width, added.Info.Height)
            : Commands.AddPicture(added.Asset, name, added.Info.Width, added.Info.Height));
        return id;
    }

    private async Task<SymbolId?> AddDrawingAsync(string file, string name, SymbolId? replace = null)
    {
        SvgImportResult drawing;
        try
        {
            drawing = await Task.Run(() =>
            {
                using var stream = File.OpenRead(file);
                return SvgImport.Read(stream, name, design.Names);
            });
        }
        catch (Exception e) when (e is SvgImportException or IOException or UnauthorizedAccessException)
        {
            return Fail(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
        }

        if (drawing.Group.Layers.Count == 0 || drawing.Width <= Length.Zero || drawing.Height <= Length.Zero)
        {
            return Fail(Wording.Format(Strings.Design_EmptyDrawing, Path.GetFileName(file)));
        }

        SymbolId? id = null;
        design.Owner.Try(() => id = replace is { } r
            ? Replaced(r, new DrawnArt([.. drawing.Group.Layers]), drawing.Width, drawing.Height)
            : Commands.AddDrawing(drawing.Group, name, drawing.Width, drawing.Height));
        if (drawing.LeftOut.Count > 0)
        {
            var parts = drawing.LeftOut.Keys.Order().Select(DesignViewModel.LeftOutText);
            design.Owner.ShowError(Wording.Format(Strings.Design_LeftOut, Path.GetFileName(file), string.Join(Strings.List_Separator, parts)));
        }

        return id;
    }

    private SymbolId Replaced(SymbolId id, SymbolArt art, Length width, Length height)
    {
        Commands.ReplaceArt(id, art, width, height);
        return id;
    }

    private void ShowSelected()
    {
        _loading = true;
        try
        {
            if (Selected is { } row)
            {
                PlacementIndex = (int)row.Symbol.Placement;
                Size = (row.Symbol.Scale * 100).ToString("0.#", Culture) + "%";
                Tint = row.Symbol.Tint;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    // The symbol drawn small, the longer side PreviewPixels across; a picture not read yet shows as a placeholder until it is.
    private Bitmap? Preview(Symbol symbol)
    {
        try
        {
            var inline = CardEvaluator.Inline(symbol);
            DrawOp op = inline.Asset is { } asset
                ? new ImageOp(Transform.Identity, 1, asset, symbol.Width, symbol.Height, ImageFit.Fill)
                : new GroupOp(Transform.Identity, 1, inline.Drawing);
            var drawing = new DisplayList(new PhysicalSize(symbol.Width, symbol.Height), Length.Zero, [op]);
            var dpi = PreviewPixels / Math.Max(symbol.Width.Inches, symbol.Height.Inches);
            using var image = SkiaRenderer.Render(drawing, dpi, withBleed: false, design.Owner.Prepare(drawing));
            using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private Func<string, string?> CheckName(SymbolId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Name_Empty
        : !Symbol.IsValidName(name.Trim()) ? Strings.Symbols_BadName
        : Current.Symbols.Any(s => s.Id != renaming && string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Name_Taken
        : null;
}
