using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using GradientStop = Hammock.Model.Templates.GradientStop;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>What fills a shape: nothing, a colour, or a gradient.</summary>
internal enum PaintKind
{
    None,
    Colour,
    Linear,
    Radial,
}

/// <summary>One colour stop of the fill's gradient, as the panel edits it: where (in %) and what colour.</summary>
internal sealed partial class StopRow(AppearanceViewModel owner) : ObservableObject
{
    [ObservableProperty]
    private string _position = "";

    [ObservableProperty]
    private string _colour = "";

    [ObservableProperty]
    private IBrush? _chip;

    public void Commit() => owner.CommitStops();

    /// <summary>The stop's colour from the colour picker.</summary>
    [RelayCommand]
    private Task PickAsync() => owner.PickStopAsync(this);

    [RelayCommand]
    private void Remove() => owner.RemoveStop(this);
}

/// <summary>
/// The Fill and Outline panel: the selected shapes' fill (none, colour or gradient), outline (colour, width,
/// corners, ends, dashes) and, for rectangles, rounded corners; and the outline around selected text (ADR 0051). It
/// shows the first selected shape, or text frame when there is no shape; a change applies to all of them.
/// </summary>
internal sealed partial class AppearanceViewModel : ObservableObject
{
    private readonly DesignViewModel _design;
    private bool _refreshing;
    private Colour _lastColour = new CmykColour(0, 0, 0, 100);
    private RgbSpace _fillSpace;
    private RgbSpace _outlineSpace;

    public AppearanceViewModel(DesignViewModel design) => _design = design;

    private static CultureInfo Culture => Wording.Culture;

    private Project Current => _design.Owner.Document.Current;

    private DesignSession? Session => _design.Session;

    public IReadOnlyList<string> FillKinds { get; } = [Resources.Strings.Paint_None, Resources.Strings.Paint_Colour, Resources.Strings.Paint_Linear, Resources.Strings.Paint_Radial];

    public IReadOnlyList<string> Joins { get; } = [Resources.Strings.Join_Miter, Resources.Strings.Join_Round, Resources.Strings.Join_Bevel];

    public IReadOnlyList<string> Caps { get; } = [Resources.Strings.Cap_Butt, Resources.Strings.Cap_Round, Resources.Strings.Cap_Square];

    public ObservableCollection<StopRow> Stops { get; } = [];

    [ObservableProperty]
    private bool _hasShapes;

    /// <summary>Whether anything selected can have an outline: a shape or text.</summary>
    [ObservableProperty]
    private bool _canOutline;

    [ObservableProperty]
    private bool _hasRectangle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSolid), nameof(IsGradient), nameof(IsLinear))]
    private int _fillKind;

    public bool IsSolid => FillKind == (int)PaintKind.Colour;

    public bool IsGradient => FillKind is (int)PaintKind.Linear or (int)PaintKind.Radial;

    public bool IsLinear => FillKind == (int)PaintKind.Linear;

    [ObservableProperty]
    private string _fillColour = "";

    [ObservableProperty]
    private IBrush? _fillChip;

    [ObservableProperty]
    private string _angle = "";

    [ObservableProperty]
    private bool _hasOutline;

    [ObservableProperty]
    private string _outlineColour = "";

    [ObservableProperty]
    private IBrush? _outlineChip;

    [ObservableProperty]
    private string _outlineWidth = "";

    [ObservableProperty]
    private int _join;

    [ObservableProperty]
    private int _cap;

    [ObservableProperty]
    private string _dashes = "";

    [ObservableProperty]
    private string _cornerRadius = "";

    /// <summary>Shows the first selected shape.</summary>
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var shapes = Session?.SelectedShapes ?? [];
            HasShapes = shapes.Count > 0;
            CanOutline = Outlined.Count > 0;
            HasRectangle = shapes.Any(s => s is RectangleLayer);
            if (shapes.Count == 0)
            {
                Stops.Clear();
                ShowOutline(LayerOutline.Of(FirstOutlined));
                return;
            }

            var shape = shapes[0];
            ShowFill(shape.Fill);
            ShowOutline(shape.Stroke);
            CornerRadius = shapes.OfType<RectangleLayer>().FirstOrDefault() is { } r
                ? LengthText.Format(r.CornerRadius, LengthUnit.Millimetre, Culture)
                : "";
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ShowFill(Paint? fill)
    {
        FillKind = (int)(fill switch
        {
            SolidPaint => PaintKind.Colour,
            LinearGradient => PaintKind.Linear,
            RadialGradient => PaintKind.Radial,
            _ => PaintKind.None,
        });
        FillChip = ColourBrushes.For(fill, Current);
        if (fill is SolidPaint s)
        {
            FillColour = Format(s.Colour);
            _fillSpace = (Current.Resolve(s.Colour) as RgbColour)?.Space ?? RgbSpace.Srgb;
            _lastColour = s.Colour;
        }

        var stops = fill switch
        {
            LinearGradient l => l.Stops,
            RadialGradient r => r.Stops,
            _ => default,
        };

        // The same rows go on, with new values: a stop's number box being dragged must stay the same box to the end.
        if (Stops.Count != stops.Count)
        {
            Stops.Clear();
            foreach (var _ in stops)
            {
                Stops.Add(new StopRow(this));
            }
        }

        foreach (var (row, stop) in Stops.Zip(stops))
        {
            row.Position = (stop.Offset * 100).ToString("0.#", Culture);
            row.Colour = Format(stop.Colour);
            row.Chip = ColourBrushes.For(stop.Colour, Current);
        }

        Angle = fill is LinearGradient lg ? TemplateEdits.AngleOf(lg).ToString("0.##", Culture) : "";
    }

    private void ShowOutline(Stroke? stroke)
    {
        HasOutline = stroke is not null;
        if (stroke is null)
        {
            OutlineColour = OutlineWidth = Dashes = "";
            OutlineChip = null;
            return;
        }

        var colour = (stroke.Paint as SolidPaint)?.Colour;
        OutlineColour = colour is null ? "" : Format(colour);
        _outlineSpace = colour is not null && Current.Resolve(colour) is RgbColour rgb ? rgb.Space : RgbSpace.Srgb;
        OutlineChip = ColourBrushes.For(stroke.Paint, Current);
        OutlineWidth = LengthText.Format(stroke.Width, LengthUnit.Point, Culture);
        Join = (int)stroke.Join;
        Cap = (int)stroke.Cap;
        Dashes = string.Join(' ', stroke.Dashes.Select(d => d.In(LengthUnit.Point).ToString("0.##", Culture)));
    }

    private string Format(Colour colour) => ColourText.Format(colour, Current, Culture);

    private bool TryColour(string text, RgbSpace space, out Colour colour) => ColourText.TryParse(text, Current, Culture, space, out colour);

    // --- Fill ---

    partial void OnFillKindChanged(int value)
    {
        if (_refreshing || Session is not { } session)
        {
            return;
        }

        var kind = (PaintKind)value;
        _design.Do(() => session.SetFill((shape, old) =>
        {
            var stops = StopsOf(old) is { Count: >= 2 } existing ? existing : NewStops(ColourOf(old));
            var box = Evaluation.LayerGeometry.LocalBounds(shape);
            return kind switch
            {
                PaintKind.Colour => new SolidPaint(ColourOf(old) ?? _lastColour),
                PaintKind.Linear => TemplateEdits.LinearAcross(box, old is LinearGradient l ? TemplateEdits.AngleOf(l) : 0, stops),
                PaintKind.Radial => TemplateEdits.RadialIn(box, stops),
                _ => null,
            };
        }));
    }

    private static ValueList<GradientStop> NewStops(Colour? from) => GradientHandles.NewStops(from);

    public void CommitFillColour()
    {
        if (TryColour(FillColour, _fillSpace, out var colour))
        {
            ApplyFill(colour);
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>The fill's field, when the selected layer's fill comes from one.</summary>
    public BoundNote FillNote => _design.Bindings.Fill;

    public BoundNote OutlineNote => _design.Bindings.Outline;

    /// <summary>The selected layers that can have an outline, the one the panel shows first: shapes, then text.</summary>
    private IReadOnlyList<Layer> Outlined => Session is { } s ? [.. s.SelectedShapes, .. s.SelectedText] : [];

    private Layer? FirstOutlined => Outlined is [var first, ..] ? first : null;

    /// <summary>The outline something without one gets: the usual one, or for text one that stands out from the words.</summary>
    private Stroke NewOutline
    {
        get
        {
            if (FirstOutlined is not TextLayer text)
            {
                return NewShapes.Stroke;
            }

            var colour = ColourBrushes.ToColor(text.Paragraphs[0].Style.Colour, Current);
            return NewShapes.AroundText(new RgbColour(colour.R, colour.G, colour.B));
        }
    }

    private IReadOnlyList<LayerId> ShapeIds => Session?.SelectedShapes.Select(s => s.Id).ToList() ?? [];

    /// <summary>The fill colour from the colour picker, or from a card field (Colour by field).</summary>
    [RelayCommand]
    private Task PickFillAsync()
    {
        var start = Session?.SelectedShapes is [{ Fill: SolidPaint s }, ..] ? s.Colour : _lastColour;
        return _design.PickLayerColourAsync(start, BoundProperty.Fill, ShapeIds, ApplyFill);
    }

    /// <summary>The outline colour from the colour picker, or from a card field.</summary>
    [RelayCommand]
    private Task PickOutlineAsync()
    {
        var start = (LayerOutline.Of(FirstOutlined) ?? NewOutline).Paint is SolidPaint s ? s.Colour : _lastColour;
        return _design.PickLayerColourAsync(start, BoundProperty.StrokeColour, [.. Outlined.Select(l => l.Id)], ApplyOutline);
    }

    /// <summary>A gradient stop's colour from the colour picker.</summary>
    public async Task PickStopAsync(StopRow row)
    {
        var index = Stops.IndexOf(row);
        var current = Session?.SelectedShapes is [var first, ..] && first.Fill is { } fill ? StopsOf(fill) : default;
        if (index < 0 || index >= current.Count || await _design.PickColourAsync(current[index].Colour) is not { } colour)
        {
            return;
        }

        SetStops(current.SetItem(index, current[index] with { Colour = colour }));
    }

    /// <summary>Fills the selected shapes with one colour (a swatch, say).</summary>
    public void ApplyFill(Colour colour)
    {
        _lastColour = colour;
        _design.Do(() => Session?.SetFill(new SolidPaint(colour)));
    }

    public void CommitAngle()
    {
        if (!double.TryParse(Angle, NumberStyles.Float, Culture, out var degrees))
        {
            Refresh();
            return;
        }

        _design.Do(() => Session?.SetFill((shape, old) => old is LinearGradient l
            ? TemplateEdits.LinearAcross(Evaluation.LayerGeometry.LocalBounds(shape), degrees, l.Stops)
            : old));
    }

    /// <summary>Applies the stops as typed. A position or colour that doesn't read is put back.</summary>
    public void CommitStops()
    {
        // Each row edits its stop's place and colour; its opacity and midpoint stay as they were.
        var current = Session?.SelectedShapes is [var first, ..] && first.Fill is { } fill ? StopsOf(fill) : default;
        var stops = new List<GradientStop>();
        foreach (var (row, i) in Stops.Select((r, i) => (r, i)))
        {
            if (!double.TryParse(row.Position.TrimEnd('%'), NumberStyles.Float, Culture, out var percent) || !TryColour(row.Colour, RgbSpace.Srgb, out var colour))
            {
                Refresh();
                return;
            }

            var offset = Math.Clamp(percent / 100, 0, 1);
            stops.Add(i < current.Count ? current[i] with { Offset = offset, Colour = colour } : new GradientStop(offset, colour));
        }

        ValueList<GradientStop> ordered = [.. stops.OrderBy(s => s.Offset)];
        if (!ordered.SequenceEqual(stops))
        {
            // Past its neighbour, a stop's row changes places: new rows, so a drag ends here instead of going on with the neighbour.
            Stops.Clear();
        }

        SetStops(ordered);
    }

    [RelayCommand]
    private void AddStop()
    {
        var current = Session?.SelectedShapes is [var first, ..] && first.Fill is { } fill ? StopsOf(fill) : default;
        if (current.Count < 2)
        {
            return;
        }

        // A new stop halfway between the two farthest apart, in the first one's colour.
        var ordered = current.OrderBy(s => s.Offset).ToList();
        var gap = ordered.Zip(ordered.Skip(1)).MaxBy(p => p.Second.Offset - p.First.Offset);
        var added = new GradientStop((gap.First.Offset + gap.Second.Offset) / 2, gap.First.Colour);
        SetStops([.. ordered.Append(added).OrderBy(s => s.Offset)]);
    }

    public void RemoveStop(StopRow row)
    {
        var index = Stops.IndexOf(row);
        var current = Session?.SelectedShapes is [var first, ..] && first.Fill is { } fill ? StopsOf(fill) : default;
        if (index >= 0 && current.Count > 2 && index < current.Count)
        {
            SetStops(current.RemoveAt(index));
        }
    }

    private void SetStops(ValueList<GradientStop> stops) =>
        _design.Do(() => Session?.SetFill((_, old) => old switch
        {
            LinearGradient l => l with { Stops = stops },
            RadialGradient r => r with { Stops = stops },
            _ => old,
        }));

    private static ValueList<GradientStop> StopsOf(Paint? paint) => paint switch
    {
        LinearGradient l => l.Stops,
        RadialGradient r => r.Stops,
        _ => default,
    };

    private static Colour? ColourOf(Paint? paint) => paint switch
    {
        SolidPaint s => s.Colour,
        LinearGradient l when l.Stops.Count > 0 => l.Stops[0].Colour,
        RadialGradient r when r.Stops.Count > 0 => r.Stops[0].Colour,
        _ => null,
    };

    // --- Outline ---

    partial void OnHasOutlineChanged(bool value)
    {
        if (!_refreshing)
        {
            var added = NewOutline;
            _design.Do(() => Session?.SetStroke(old => value ? old ?? added : null));
        }
    }

    partial void OnJoinChanged(int value) => ChangeStroke(s => s with { Join = (LineJoin)value });

    partial void OnCapChanged(int value) => ChangeStroke(s => s with { Cap = (LineCap)value });

    /// <summary>Applies the outline's colour, width and dashes as typed. Text that doesn't read is put back.</summary>
    public void CommitOutline()
    {
        var widthOk = LengthText.TryParse(OutlineWidth, Culture, LengthUnit.Point, out var width) && width >= Length.Zero;
        var colourOk = TryColour(OutlineColour, _outlineSpace, out var colour);
        var dashes = new List<Length>();
        var dashesOk = Dashes.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(part =>
        {
            var ok = LengthText.TryParse(part, Culture, LengthUnit.Point, out var d) && d > Length.Zero;
            dashes.Add(d);
            return ok;
        });
        if (!widthOk || !colourOk || !dashesOk)
        {
            Refresh();
            return;
        }

        ChangeStroke(s => s with { Paint = new SolidPaint(colour), Width = width, Dashes = [.. dashes] });
    }

    /// <summary>Outlines the selected shapes and text in one colour (a swatch, say), adding an outline where there is none.</summary>
    public void ApplyOutline(Colour colour)
    {
        var added = NewOutline;
        _design.Do(() => Session?.SetStroke(old => (old ?? added) with { Paint = new SolidPaint(colour) }));
    }

    private void ChangeStroke(Func<Stroke, Stroke> change)
    {
        if (!_refreshing)
        {
            _design.Do(() => Session?.SetStroke(old => old is null ? null : change(old)));
        }
    }

    // --- Corners ---

    public void CommitCornerRadius()
    {
        if (LengthText.TryParse(CornerRadius, Culture, LengthUnit.Millimetre, out var radius) && radius >= Length.Zero)
        {
            _design.Do(() => Session?.SetCornerRadius(radius));
        }
        else
        {
            Refresh();
        }
    }
}
