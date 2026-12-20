using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.Typesetting;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Imaging;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Graphics.Svg;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>A template in the designer's list; <see cref="IsSetTemplate"/> marks the selected set's own.</summary>
internal sealed record TemplateItem(TemplateId Id, string Name, bool IsSetTemplate);

/// <summary>A card the designer can preview the template with.</summary>
internal sealed record PreviewCard(CardId Id, string Label);

/// <summary>One row of the layers panel: a layer, indented by how deep it sits in groups.</summary>
internal sealed partial class LayerRow(DesignViewModel owner, LayerId id, string name, int depth, string kind, bool visible, bool locked) : ObservableObject
{
    public LayerId Id { get; } = id;

    public string Name { get; } = name;

    public int Depth { get; } = depth;

    /// <summary>The icon key for the layer's kind.</summary>
    public string Kind { get; } = kind;

    public double Indent => Depth * 14;

    public bool Visible { get; } = visible;

    public bool Locked { get; } = locked;

    /// <summary>What the row shows; two rows with the same key look the same.</summary>
    public (LayerId, string, int, bool, bool) Key => (Id, Name, Depth, Visible, Locked);

    [RelayCommand]
    private void ToggleVisible() => owner.SetVisible(Id, !Visible);

    [RelayCommand]
    private void ToggleLocked() => owner.SetLocked(Id, !Locked);
}

/// <summary>
/// The Design mode: the project's templates, the open template's layers, the canvas session (selection and
/// tools), the selected layer's properties in millimetres (decision I), and the card it is previewed with.
/// </summary>
internal sealed partial class DesignViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private bool _syncing;

    public DesignViewModel(ProjectViewModel project, IDialogs dialogs)
    {
        _project = project;
        _dialogs = dialogs;
        Appearance = new AppearanceViewModel(this);
        Swatches = new SwatchesViewModel(this, dialogs);
        Text = new TextViewModel(this, dialogs);
        Art = new CardArtViewModel(this, dialogs);
        Bindings = new BindingsViewModel(this);
        _project.Typesetter.Changed += OnFontsChanged;
        _project.Pictures.Changed += OnPicturesChanged;
        _project.ArtPictures.Changed += OnPicturesChanged;
        _project.ArtFilesChanged += OnPicturesChanged;
        Names = new LayerNames(Strings.Layer_Rectangle, Strings.Layer_Ellipse, Strings.Layer_ArtFrame, Strings.Layer_Group, Strings.Layer_Path, Strings.Layer_ClipGroup, Strings.Layer_Text);
        Refresh();
    }

    private TemplateCommands Commands => _project.Session.Templates;

    /// <summary>The project this designer edits, for the panels that work alongside it.</summary>
    public ProjectViewModel Owner => _project;

    /// <summary>The Fill and Outline panel.</summary>
    public AppearanceViewModel Appearance { get; }

    /// <summary>The Swatches panel.</summary>
    public SwatchesViewModel Swatches { get; }

    /// <summary>The Text panel.</summary>
    public TextViewModel Text { get; }

    /// <summary>The Card art panel.</summary>
    public CardArtViewModel Art { get; }

    /// <summary>The From card data panel: the selected layer's properties bound to fields.</summary>
    public BindingsViewModel Bindings { get; }

    /// <summary>The cards this template is previewed with: the ones it is drawn for.</summary>
    public IReadOnlyList<Card> TemplateCards =>
        [.. PreviewCards.Select(p => Current.Cards.TryGetValue(p.Id, out var c) ? c : null).OfType<Card>()];

    /// <summary>
    /// Opens the colour picker for a colour of the selected layers, offering to take it from a card field. OK applies
    /// the colour with <paramref name="apply"/> and binds (or unbinds) <paramref name="property"/> of
    /// <paramref name="layers"/>, as one undo step. The colour stays the layer's own, shown on cards whose value
    /// names no colour.
    /// </summary>
    public async Task PickLayerColourAsync(Colour start, BoundProperty property, IReadOnlyList<LayerId> layers, Action<Colour> apply)
    {
        if (Session is not { } session || layers.Count == 0)
        {
            return;
        }

        var bound = layers.Select(l => session.Template.BindingOf(l, property)).Distinct().ToList();
        var picker = new ColourPickerViewModel(_project, _dialogs, start, offerSwatches: true, TemplateCards, bound is [{ } field] ? field : null);
        if (!await _dialogs.PickColourAsync(picker) || Session is not { } now || now.TemplateId != session.TemplateId)
        {
            return;
        }

        _project.BeginMergedEdits();
        try
        {
            apply(picker.Colour);
            foreach (var layer in layers.Where(l => now.Template.FindLayer(l) is not null && now.Template.BindingOf(l, property) != picker.Field))
            {
                Do(() => Commands.Bind(now.TemplateId, layer, property, picker.Field));
            }
        }
        finally
        {
            _project.EndMergedEdits();
        }
    }

    /// <summary>Opens the colour picker for a colour that can't come from a field (a gradient stop); null when cancelled.</summary>
    public async Task<Colour?> PickColourAsync(Colour start)
    {
        var picker = new ColourPickerViewModel(_project, _dialogs, start);
        return await _dialogs.PickColourAsync(picker) ? picker.Colour : null;
    }

    /// <summary>Runs a change; a refused edit becomes a message, and so does one the layers can't take (a clipping mask that isn't a shape, say).</summary>
    public void Do(Action action)
    {
        try
        {
            _project.Try(action);
        }
        catch (InvalidOperationException e) when (e is not ObjectDisposedException)
        {
            _project.ShowError(Strings.Error_EditRefused);
        }
    }

    private Project Current => _project.Document.Current;

    public LayerNames Names { get; }

    public ObservableCollection<TemplateItem> Templates { get; } = [];

    public ObservableCollection<LayerRow> Layers { get; } = [];

    public ObservableCollection<PreviewCard> PreviewCards { get; } = [];

    /// <summary>The selected rows of the layers panel, kept in step with the canvas selection.</summary>
    public ObservableCollection<LayerRow> SelectedLayers { get; } = [];

    [ObservableProperty]
    private TemplateItem? _selectedTemplate;

    [ObservableProperty]
    private PreviewCard? _previewCard;

    [ObservableProperty]
    private DesignSession? _session;

    [ObservableProperty]
    private DisplayList? _drawing;

    /// <summary>The preview card's text, laid out, and its pictures: what the canvas draws the card with.</summary>
    [ObservableProperty]
    private CardSources _sources = CardSources.None;

    [ObservableProperty]
    private string? _templateLabel;

    public bool HasTemplate => Session is not null;

    public bool HasSingleSelection => Session?.Selection.Count == 1;

    public bool HasSelection => Session?.Selection.Count > 0;

    public DesignTool Tool => Session?.Tool ?? DesignTool.Select;

    public bool IsSelectTool => Tool == DesignTool.Select;

    public bool IsRectangleTool => Tool == DesignTool.Rectangle;

    public bool IsEllipseTool => Tool == DesignTool.Ellipse;

    public bool IsArtFrameTool => Tool == DesignTool.ArtFrame;

    public bool IsTextTool => Tool == DesignTool.Text;

    public bool IsPenTool => Tool == DesignTool.Pen;

    public bool IsDirectSelectTool => Tool == DesignTool.DirectSelect;

    /// <summary>The selected set, which templates are made for; nothing can be designed without one.</summary>
    public bool HasSet => _project.SelectedSet is not null;

    /// <summary>A set is chosen but there is no template to open yet.</summary>
    public bool ShowNoTemplate => HasSet && !HasTemplate;

    // --- Properties of the one selected layer, as text in millimetres ---

    [ObservableProperty]
    private string _layerName = "";

    [ObservableProperty]
    private string _x = "";

    [ObservableProperty]
    private string _y = "";

    [ObservableProperty]
    private string _width = "";

    [ObservableProperty]
    private string _height = "";

    [ObservableProperty]
    private string _rotation = "";

    [ObservableProperty]
    private string _opacity = "";

    partial void OnSelectedTemplateChanged(TemplateItem? value)
    {
        if (_syncing)
        {
            return;
        }

        if (Session is { } old)
        {
            old.Cancel();
            old.FinishPen();
            old.Changed -= OnSessionChanged;
        }

        Session = value is null ? null : new DesignSession(Commands, value.Id, Names);
        if (Session is not null)
        {
            Session.Changed += OnSessionChanged;
        }

        OnPropertyChanged(nameof(HasTemplate));
        OnPropertyChanged(nameof(ShowNoTemplate));
        ToolChanged();
        RefreshTemplate();
    }

    partial void OnPreviewCardChanged(PreviewCard? value)
    {
        RefreshDrawing();
        Text.Refresh();
    }

    /// <summary>Opens the variant rules of the open template.</summary>
    [RelayCommand]
    private async Task ShowRulesAsync()
    {
        if (Session is { } session)
        {
            await _dialogs.ShowRulesEditorAsync(new RulesEditorViewModel(this, session.TemplateId));
        }
    }

    /// <summary>Brings everything up to date after any change to the project or a new set being chosen.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(HasSet));
        OnPropertyChanged(nameof(ShowNoTemplate));
        _syncing = true;
        try
        {
            var set = _project.SelectedSet is { } s ? Current.FindSet(s.Id) : null;
            Replace(Templates, [.. Current.Templates.Values
                .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => new TemplateItem(t.Id, t.Name, set?.Template == t.Id))]);

            var keep = SelectedTemplate?.Id;
            var chosen = Templates.FirstOrDefault(t => t.Id == keep) ?? Templates.FirstOrDefault(t => t.IsSetTemplate) ?? Templates.FirstOrDefault();
            var changed = chosen?.Id != Session?.TemplateId;
            SelectedTemplate = chosen;

            var previewId = PreviewCard?.Id;
            var previews = new List<PreviewCard>();
            if (set is not null)
            {
                var name = Current.Schema.Fields.FirstOrDefault(f => f.Type is FieldType.Text);
                foreach (var card in Current.Cards.Values.Where(c => c.Set == set.Id))
                {
                    var label = name is not null && card.Get(name.Id) is { } v ? Wording.Of(v) : "";
                    previews.Add(new PreviewCard(card.Id, label.Length > 0 ? label : Wording.Format(Strings.Design_CardNumber, previews.Count + 1)));
                }
            }

            Replace(PreviewCards, previews);

            PreviewCard = PreviewCards.FirstOrDefault(p => p.Id == previewId) ?? PreviewCards.FirstOrDefault();
            _syncing = false;
            if (changed)
            {
                OnSelectedTemplateChanged(chosen);
            }
            else
            {
                RefreshTemplate();
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        SyncSelection();
        RefreshProperties();
        Appearance.Refresh();
        Text.Refresh();
        Art.Refresh();
        Bindings.Refresh();
        ToolChanged();
    }

    private void ToolChanged()
    {
        OnPropertyChanged(nameof(Tool));
        OnPropertyChanged(nameof(IsSelectTool));
        OnPropertyChanged(nameof(IsRectangleTool));
        OnPropertyChanged(nameof(IsEllipseTool));
        OnPropertyChanged(nameof(IsArtFrameTool));
        OnPropertyChanged(nameof(IsTextTool));
        OnPropertyChanged(nameof(IsPenTool));
        OnPropertyChanged(nameof(IsDirectSelectTool));
    }

    private void RefreshTemplate()
    {
        var rows = new List<LayerRow>();
        if (Session is { } session && Current.FindTemplate(session.TemplateId) is { } template)
        {
            AddRows(rows, template.Layers, 0);
            TemplateLabel = template.Name;
        }
        else
        {
            TemplateLabel = null;
        }

        if (!rows.Select(r => r.Key).SequenceEqual(Layers.Select(r => r.Key)))
        {
            _syncing = true;
            try
            {
                Layers.Clear();
                foreach (var row in rows)
                {
                    Layers.Add(row);
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        RefreshDrawing();
        SyncSelection();
        RefreshProperties();
        Appearance.Refresh();
        Text.Refresh();
        Swatches.Refresh();
    }

    /// <summary>Changes a list only if its items differ, so lists bound to it keep their place and selection.</summary>
    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        if (!items.SequenceEqual(target))
        {
            target.Clear();
            foreach (var item in items)
            {
                target.Add(item);
            }
        }
    }

    private void AddRows(List<LayerRow> rows, ValueList<Layer> layers, int depth)
    {
        // The panel lists the top of the drawing first, as layers panels do.
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            var l = layers[i];
            rows.Add(new LayerRow(this, l.Id, l.Name, depth, KindIcon(l), l.Visible, l.Locked));
            if (l is GroupLayer g)
            {
                AddRows(rows, g.Layers, depth + 1);
            }
        }
    }

    private static string KindIcon(Layer layer) => layer switch
    {
        GroupLayer => "Icon.Group",
        EllipseLayer => "Icon.Ellipse",
        ArtFrameLayer or ImageLayer => "Icon.ArtFrame",
        TextLayer => "Icon.Text",
        _ => "Icon.Rectangle",
    };

    private void RefreshDrawing()
    {
        if (Session is not { } session || Current.FindTemplate(session.TemplateId) is not { } template)
        {
            Drawing = null;
            Sources = CardSources.None;
            Art.Refresh();
            Bindings.Refresh();
            return;
        }

        var card = PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : Card.Create(default);
        var drawing = CardEvaluator.Evaluate(Current, template, card, v => Wording.Of(v));

        // Text and pictures first, so the canvas never draws the new card with the old card's.
        Sources = _project.Prepare(drawing);
        Drawing = drawing;
        Art.Refresh();
        Bindings.Refresh();
    }

    private void OnFontsChanged(object? sender, EventArgs e)
    {
        RefreshDrawing();
        Text.FontsChanged();
    }

    private void OnPicturesChanged(object? sender, EventArgs e) => RefreshDrawing();

    public void Dispose()
    {
        _project.Typesetter.Changed -= OnFontsChanged;
        _project.Pictures.Changed -= OnPicturesChanged;
        _project.ArtPictures.Changed -= OnPicturesChanged;
        _project.ArtFilesChanged -= OnPicturesChanged;
    }

    private void SyncSelection()
    {
        _syncing = true;
        try
        {
            var selected = Session?.Selection ?? [];
            SelectedLayers.Clear();
            foreach (var row in Layers.Where(r => selected.Contains(r.Id)))
            {
                SelectedLayers.Add(row);
            }
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasSingleSelection));
    }

    /// <summary>The layers panel's selection changed: select the same layers on the canvas.</summary>
    public void SelectLayers(IEnumerable<LayerId> layers)
    {
        if (!_syncing)
        {
            Session?.Select(layers);
        }
    }

    private void RefreshProperties()
    {
        if (Session is not { } session || session.Selection.Count != 1 || session.Template.FindLayer(session.Selection[0]) is not { } layer)
        {
            LayerName = X = Y = Width = Height = Rotation = Opacity = "";
            return;
        }

        var box = LayerGeometry.LocalBounds(layer);
        var corner = Corner(layer);
        _shown = new Shown(
            layer.Name,
            Mm(corner.X),
            Mm(corner.Y),
            Mm(box.Width * Math.Abs(layer.Transform.ScaleX)),
            Mm(box.Height * Math.Abs(layer.Transform.ScaleY)),
            layer.Transform.Rotation.ToString("0.##", Wording.Culture),
            (layer.Opacity * 100).ToString("0.#", Wording.Culture));
        (LayerName, X, Y, Width, Height, Rotation, Opacity) = _shown;
    }

    /// <summary>A length as the panel shows it: millimetres to a hundredth, which is finer than print can hold.</summary>
    private static string Mm(double points)
    {
        var mm = Math.Round(Length.From(points, LengthUnit.Point).In(LengthUnit.Millimetre), 2, MidpointRounding.AwayFromZero);
        return LengthText.Format(Length.From((double)mm, LengthUnit.Millimetre), LengthUnit.Millimetre, Wording.Culture);
    }

    /// <summary>
    /// What the panel last showed. A box still showing it keeps the exact value, so renaming a layer doesn't
    /// also move it by the rounding.
    /// </summary>
    private sealed record Shown(string Name, string X, string Y, string Width, string Height, string Rotation, string Opacity);

    private Shown? _shown;

    // --- Templates ---

    [RelayCommand]
    private async Task NewTemplateAsync()
    {
        if (_project.SelectedSet is not { } set)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Design_NewTemplateTitle, Strings.Design_TemplateName, Commands.FreeName(Strings.Design_DefaultTemplateName), CheckName(null));
        if (name is not null)
        {
            TemplateId? id = null;
            if (_project.Try(() => id = Commands.NewTemplate(set.Id, name)) && id is { } created)
            {
                SelectedTemplate = Templates.FirstOrDefault(t => t.Id == created);
            }
        }
    }

    [RelayCommand]
    private async Task RenameTemplateAsync()
    {
        if (SelectedTemplate is not { } t)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Design_RenameTemplateTitle, Strings.Design_TemplateName, t.Name, CheckName(t.Id));
        if (name is not null)
        {
            _project.Try(() => Commands.RenameTemplate(t.Id, name));
        }
    }

    [RelayCommand]
    private async Task DeleteTemplateAsync()
    {
        if (SelectedTemplate is not { } t)
        {
            return;
        }

        var answer = await _dialogs.ChooseAsync(Strings.Design_DeleteTemplateTitle, Wording.Format(Strings.Design_DeleteTemplateMessage, t.Name),
            [new DialogOption(Strings.Design_DeleteTemplateConfirm, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
        if (answer == 0)
        {
            _project.Try(() => Commands.DeleteTemplate(t.Id));
        }
    }

    [RelayCommand]
    private void UseForSet()
    {
        if (SelectedTemplate is { } t && _project.SelectedSet is { } set)
        {
            _project.Try(() => Commands.UseTemplate(set.Id, t.Id));
        }
    }

    private Func<string, string?> CheckName(TemplateId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Name_Empty
        : Current.Templates.Values.Any(t => t.Id != renaming && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Name_Taken
        : null;

    // --- Tools and actions on the selection ---

    [RelayCommand]
    private void UseTool(DesignTool tool)
    {
        if (Session is { } session)
        {
            session.Tool = tool;
            ToolChanged();
        }
    }

    [RelayCommand]
    private void Align(AlignTo edge) => Do(s => s.Align(edge));

    [RelayCommand]
    private void DistributeAcross() => Do(s => s.Distribute(horizontally: true));

    [RelayCommand]
    private void DistributeDown() => Do(s => s.Distribute(horizontally: false));

    [RelayCommand]
    private void BringForward() => Do(s => s.Arrange(1));

    [RelayCommand]
    private void SendBackward() => Do(s => s.Arrange(-1));

    [RelayCommand]
    private void BringToFront() => Do(s => s.Arrange(int.MaxValue / 2));

    [RelayCommand]
    private void SendToBack() => Do(s => s.Arrange(-(int.MaxValue / 2)));

    [RelayCommand]
    private void Group() => Refusable(s => s.Group(), Strings.Design_CannotGroup);

    [RelayCommand]
    private void Ungroup() => Refusable(s => s.Ungroup(), Strings.Design_CannotUngroup);

    /// <summary>Runs an action the edits may refuse because of how the layers sit; says why when they do.</summary>
    private void Refusable(Action<DesignSession> action, string refusal)
    {
        try
        {
            Do(action);
        }
        catch (InvalidOperationException)
        {
            _project.ShowError(refusal);
        }
    }

    [RelayCommand]
    private void DeleteSelection() => Do(s => s.DeleteSelection());

    [RelayCommand]
    private void SelectAll() => Do(s => s.SelectAll());

    public void Nudge(double dx, double dy) => Do(s => s.Nudge(dx, dy));

    /// <summary>Esc: abandons a drag, or ends the path the pen is drawing.</summary>
    public void CancelDrag()
    {
        Session?.Cancel();
        Session?.FinishPen();
    }

    /// <summary>Enter: ends the path the pen is drawing.</summary>
    public void FinishPen() => Session?.FinishPen();

    // --- Placing graphics ---

    /// <summary>
    /// Ctrl+Shift+P: asks for pictures and SVG drawings and places each on the card. Pictures are copied into the
    /// project and placed at their own size; drawings become editable layers.
    /// </summary>
    [RelayCommand]
    private async Task PlaceAsync()
    {
        if (Session is null)
        {
            return;
        }

        foreach (var file in await _dialogs.PickGraphicFilesAsync(Strings.Design_PlaceTitle))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (string.Equals(Path.GetExtension(file), ".svg", StringComparison.OrdinalIgnoreCase))
            {
                await PlaceDrawingAsync(file, name);
            }
            else if (ProjectAssets.IsAssetFile(file))
            {
                await PlacePictureAsync(file, name);
            }
            else
            {
                _project.ShowError(Wording.Format(Strings.Design_NotAGraphic, Path.GetFileName(file)));
            }
        }
    }

    private async Task PlacePictureAsync(string file, string name)
    {
        var assets = _project.Session.Assets;
        (string Asset, PictureInfo Info)? placed;
        try
        {
            // Read first, so a damaged file is never copied in.
            placed = await Task.Run(() =>
            {
                var info = PictureFiles.Inspect(file);
                return (assets.Add(file)!, info);
            });
        }
        catch (Exception e) when (e is UnreadablePictureException or IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
            return;
        }

        var (asset, info) = placed.Value;
        Do(s => s.PlacePicture(asset, name, info.Width, info.Height));
    }

    private async Task PlaceDrawingAsync(string file, string name)
    {
        SvgImportResult drawing;
        try
        {
            drawing = await Task.Run(() =>
            {
                using var stream = File.OpenRead(file);
                return SvgImport.Read(stream, name, Names);
            });
        }
        catch (Exception e) when (e is SvgImportException or IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
            return;
        }

        if (drawing.Group.Layers.Count == 0)
        {
            _project.ShowError(Wording.Format(Strings.Design_EmptyDrawing, Path.GetFileName(file)));
            return;
        }

        Do(s => s.PlaceDrawing(drawing.Group, drawing.Width, drawing.Height));
        if (drawing.LeftOut.Count > 0)
        {
            var parts = drawing.LeftOut.Keys.Order().Select(LeftOutText);
            _project.ShowError(Wording.Format(Strings.Design_LeftOut, Path.GetFileName(file), string.Join(Strings.List_Separator, parts)));
        }
    }

    private static string LeftOutText(SvgLeftOut part) => part switch
    {
        SvgLeftOut.Text => Strings.Design_LeftOut_Text,
        SvgLeftOut.Picture => Strings.Design_LeftOut_Picture,
        SvgLeftOut.Mask => Strings.Design_LeftOut_Mask,
        SvgLeftOut.Effect => Strings.Design_LeftOut_Effect,
        SvgLeftOut.Pattern => Strings.Design_LeftOut_Pattern,
        _ => part.ToString(),
    };

    [RelayCommand]
    private void MakeClippingMask() => Refusable(s => s.MakeClippingMask(), Strings.Design_CannotClip);

    [RelayCommand]
    private void ReleaseClippingMask() => Do(s => s.ReleaseClippingMask());

    private void Do(Action<DesignSession> action)
    {
        if (Session is { } session)
        {
            _project.Try(() => action(session));
        }
    }

    public void SetVisible(LayerId layer, bool visible) => WithTemplate(id => Commands.SetVisible(id, layer, visible));

    public void SetLocked(LayerId layer, bool locked) => WithTemplate(id => Commands.SetLocked(id, layer, locked));

    private void WithTemplate(Action<TemplateId> action)
    {
        if (Session is { } session)
        {
            _project.Try(() => action(session.TemplateId));
        }
    }

    // --- Typing into the properties panel ---

    /// <summary>Applies the property fields' text to the selected layer. Text that isn't a number is put back.</summary>
    public void CommitProperties()
    {
        if (Session is not { } session || session.Selection.Count != 1 || session.Template.FindLayer(session.Selection[0]) is not { } layer)
        {
            return;
        }

        var id = layer.Id;
        var shown = _shown;
        var box = LayerGeometry.LocalBounds(layer);
        var transform = layer.Transform;
        var oldW = box.Width * Math.Abs(transform.ScaleX);
        var oldH = box.Height * Math.Abs(transform.ScaleY);

        // A box whose text is unchanged keeps the exact value; a changed one must read as a number.
        var corner = Corner(layer);
        var ok = Read(X, shown?.X, corner.X, TryMm, out var x)
            & Read(Y, shown?.Y, corner.Y, TryMm, out var y)
            & Read(Width, shown?.Width, oldW, TryMm, out var w)
            & Read(Height, shown?.Height, oldH, TryMm, out var h)
            & Read(Rotation, shown?.Rotation, transform.Rotation, TryNumber, out var rotation)
            & Read(Opacity, shown?.Opacity, layer.Opacity * 100, TryNumber, out var opacity);
        if (!ok || w <= 0 || h <= 0)
        {
            RefreshProperties();
            return;
        }

        var name = string.IsNullOrWhiteSpace(LayerName) ? layer.Name : LayerName.Trim();
        _project.Try(() => Commands.Apply(EditLabels.EditLayer, session.TemplateId, t =>
        {
            if (w != oldW || h != oldH)
            {
                t = TemplateEdits.Resize(t, id, new RectD(box.X, box.Y, box.Width * w / oldW, box.Height * h / oldH));
            }

            return t.UpdateLayer(id, l =>
            {
                var at = Corner(l);
                return l with
                {
                    Name = name,
                    Opacity = Math.Clamp(opacity / 100, 0, 1),
                    Transform = l.Transform with
                    {
                        X = x == corner.X ? l.Transform.X : Length.From(l.Transform.X.Points + x - at.X, LengthUnit.Point),
                        Y = y == corner.Y ? l.Transform.Y : Length.From(l.Transform.Y.Points + y - at.Y, LengthUnit.Point),
                        Rotation = rotation,
                    },
                };
            });
        }));
        RefreshProperties();
    }

    /// <summary>
    /// Where X and Y put a layer: the top-left of its own box as its parent sees it. A shape's box starts at its
    /// origin; a group's starts where its contents do, which is what the eye goes by.
    /// </summary>
    private static PointD Corner(Layer layer)
    {
        var box = LayerGeometry.LocalBounds(layer);
        return Affine.Of(layer.Transform).Apply(new PointD(box.X, box.Y));
    }

    private delegate bool Parser(string text, out double value);

    private static bool Read(string text, string? shown, double current, Parser parse, out double value)
    {
        if (text == shown)
        {
            value = current;
            return true;
        }

        return parse(text, out value);
    }

    private static bool TryMm(string text, out double points)
    {
        var ok = LengthText.TryParse(text, Wording.Culture, LengthUnit.Millimetre, out var length);
        points = ok ? length.Points : 0;
        return ok;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, Wording.Culture, out value);
}
