using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.VisualTree;
using Hammock.App.Drawing;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Services.Design;
using SkiaSharp;

namespace Hammock.App.Controls;

/// <summary>
/// The designer's canvas: the template drawn on a card-sized artboard, with its trim, bleed and safe guides,
/// zoomed and panned, and the selection on top. It only turns pointer input into card points: what a press
/// or drag does is <see cref="DesignSession"/>'s business. The card is drawn by the same renderer as every
/// export (ADR 0018), so what you edit is what you get.
/// </summary>
public sealed class CardCanvas : Control
{
    public static readonly StyledProperty<DesignSession?> SessionProperty =
        AvaloniaProperty.Register<CardCanvas, DesignSession?>(nameof(Session));

    public static readonly StyledProperty<DisplayList?> DrawingProperty =
        AvaloniaProperty.Register<CardCanvas, DisplayList?>(nameof(Drawing));

    public static readonly StyledProperty<CardSources?> SourcesProperty =
        AvaloniaProperty.Register<CardCanvas, CardSources?>(nameof(Sources));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<CardCanvas, string?>(nameof(Label));

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(Background));

    public static readonly StyledProperty<IBrush?> DotBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(DotBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> GuideBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(GuideBrush));

    public static readonly StyledProperty<IBrush?> LabelBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(LabelBrush));

    public static readonly StyledProperty<IBrush?> ProblemBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(ProblemBrush));

    public static readonly StyledProperty<IBrush?> CautionBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(CautionBrush));

    public static readonly StyledProperty<bool> ArtboardFilledProperty =
        AvaloniaProperty.Register<CardCanvas, bool>(nameof(ArtboardFilled));

    public static readonly StyledProperty<IBrush?> ArtboardBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(ArtboardBrush));

    public static readonly StyledProperty<DisplayList?> IsolatedDrawingProperty =
        AvaloniaProperty.Register<CardCanvas, DisplayList?>(nameof(IsolatedDrawing));

    /// <summary>How much of the card shows through the veil over it in isolation mode.</summary>
    public const double IsolationVeil = 0.7;

    /// <summary>Whether rulers run along the top and left, in millimetres from the trim's corner (View → Rulers).</summary>
    public static readonly StyledProperty<bool> ShowsRulersProperty =
        AvaloniaProperty.Register<CardCanvas, bool>(nameof(ShowsRulers));

    /// <summary>Whether the template's ruler guides show, and snap (View → Guides).</summary>
    public static readonly StyledProperty<bool> ShowsGuidesProperty =
        AvaloniaProperty.Register<CardCanvas, bool>(nameof(ShowsGuides), defaultValue: true);

    /// <summary>Whether ruler guides stay put (View → Lock Guides).</summary>
    public static readonly StyledProperty<bool> GuidesLockedProperty =
        AvaloniaProperty.Register<CardCanvas, bool>(nameof(GuidesLocked));

    /// <summary>The rulers' background.</summary>
    public static readonly StyledProperty<IBrush?> RulerBrushProperty =
        AvaloniaProperty.Register<CardCanvas, IBrush?>(nameof(RulerBrush));

    /// <summary>How wide the rulers are, in screen pixels.</summary>
    public const double RulerWidth = 20;

    // How strongly ruler guides show: plainly there, yet quieter than the snap line that lights up on one.
    private const double GuideOpacity = 0.6;

    public static readonly StyledProperty<bool> ShowsPasteboardProperty =
        AvaloniaProperty.Register<CardCanvas, bool>(nameof(ShowsPasteboard));

    /// <summary>How strongly what lies outside the card shows on the pasteboard: enough to find and grab, plainly not printed.</summary>
    public const double PasteboardOpacity = 0.35;

    private const double GripSize = 7;
    private const double FitMargin = 48;

    private double _zoom = 1;
    private Vector _pan;
    private bool _fitted;
    private Point? _panFrom;
    private bool _spaceHeld;
    private Point? _lastPointer;

    // The point or handle of a path under the pointer, which is lit up.
    private (PointD At, bool IsHandle)? _under;

    // Whether the pointer is over the end a symmetrical path's axis is dragged by.
    private bool _axisUnder;

    static CardCanvas()
    {
        AffectsRender<CardCanvas>(DrawingProperty, SourcesProperty, LabelProperty, BackgroundProperty, ArtboardFilledProperty, ArtboardBrushProperty, AccentBrushProperty, ShowsPasteboardProperty, IsolatedDrawingProperty, ShowsRulersProperty, ShowsGuidesProperty, RulerBrushProperty);
        FocusableProperty.OverrideDefaultValue<CardCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<CardCanvas>(true);
    }

    public DesignSession? Session
    {
        get => GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    /// <summary>The card to show, as the template draws it for the preview card.</summary>
    public DisplayList? Drawing
    {
        get => GetValue(DrawingProperty);
        set => SetValue(DrawingProperty, value);
    }

    /// <summary>The card's text, laid out ahead of drawing (text is set on the UI thread, drawn on the render thread).</summary>
    public CardSources? Sources
    {
        get => GetValue(SourcesProperty);
        set => SetValue(SourcesProperty, value);
    }

    /// <summary>The artboard's name, shown above it.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public IBrush? DotBrush
    {
        get => GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>The colour of the marker on a frame whose words don't all fit (Illustrator's red plus).</summary>
    public IBrush? ProblemBrush
    {
        get => GetValue(ProblemBrushProperty);
        set => SetValue(ProblemBrushProperty, value);
    }

    /// <summary>The colour that outlines a frame set in a stand-in because its font is missing.</summary>
    public IBrush? CautionBrush
    {
        get => GetValue(CautionBrushProperty);
        set => SetValue(CautionBrushProperty, value);
    }

    /// <summary>Whether the artboard (the card's sheet, out to the bleed) is filled; otherwise only outlined.</summary>
    /// <summary>
    /// In isolation mode, what is being worked inside, drawn at full strength over a veil across the rest of the
    /// card (as Illustrator fades everything else); null otherwise.
    /// </summary>
    public DisplayList? IsolatedDrawing
    {
        get => GetValue(IsolatedDrawingProperty);
        set => SetValue(IsolatedDrawingProperty, value);
    }

    /// <summary>Whether what lies outside the card shows faded around it (the Design canvas), or is cut off at the bleed.</summary>
    public bool ShowsPasteboard
    {
        get => GetValue(ShowsPasteboardProperty);
        set => SetValue(ShowsPasteboardProperty, value);
    }

    public bool ArtboardFilled
    {
        get => GetValue(ArtboardFilledProperty);
        set => SetValue(ArtboardFilledProperty, value);
    }

    /// <summary>The artboard's colour, for its outline or its fill; null for the accent.</summary>
    public IBrush? ArtboardBrush
    {
        get => GetValue(ArtboardBrushProperty);
        set => SetValue(ArtboardBrushProperty, value);
    }

    private IBrush Artboard => ArtboardBrush ?? AccentBrush ?? Brushes.Lime;

    public bool ShowsRulers
    {
        get => GetValue(ShowsRulersProperty);
        set => SetValue(ShowsRulersProperty, value);
    }

    public bool ShowsGuides
    {
        get => GetValue(ShowsGuidesProperty);
        set => SetValue(ShowsGuidesProperty, value);
    }

    public bool GuidesLocked
    {
        get => GetValue(GuidesLockedProperty);
        set => SetValue(GuidesLockedProperty, value);
    }

    public IBrush? RulerBrush
    {
        get => GetValue(RulerBrushProperty);
        set => SetValue(RulerBrushProperty, value);
    }

    public IBrush? GuideBrush
    {
        get => GetValue(GuideBrushProperty);
        set => SetValue(GuideBrushProperty, value);
    }

    public IBrush? LabelBrush
    {
        get => GetValue(LabelBrushProperty);
        set => SetValue(LabelBrushProperty, value);
    }

    /// <summary>Screen pixels per point.</summary>
    public double Zoom => _zoom;

    /// <summary>Zooms so the whole card, with its bleed, fits the canvas.</summary>
    public void FitCard()
    {
        if (Drawing is not { } d || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            _fitted = false;
            return;
        }

        var bleed = d.Bleed.Points;
        var (w, h) = (d.Size.Width.Points + (2 * bleed), d.Size.Height.Points + (2 * bleed));
        _zoom = Math.Max(0.05, Math.Min((Bounds.Width - (2 * FitMargin)) / w, (Bounds.Height - (2 * FitMargin)) / h));
        _pan = new Vector((Bounds.Width - (d.Size.Width.Points * _zoom)) / 2, (Bounds.Height - (d.Size.Height.Points * _zoom)) / 2);
        _fitted = true;
        ViewMoved();
    }

    /// <summary>Zooms by <paramref name="factor"/> keeping the card point under <paramref name="anchor"/> (screen) still.</summary>
    public void ZoomBy(double factor, Point? anchor = null)
    {
        var at = anchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var card = ToCard(at);
        _zoom = Math.Clamp(_zoom * factor, 0.05, 64);
        _pan = new Vector(at.X - (card.X * _zoom), at.Y - (card.Y * _zoom));
        ViewMoved();
    }

    /// <summary>The card moved or was zoomed on screen: anything placed over it should follow.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>
    /// A double-click on the card with the selection tool (or with no design session, as in the card window), at this card
    /// point: a request to edit the text there in place.
    /// </summary>
    public event EventHandler<PointD>? DoubleClicked;

    private void ViewMoved()
    {
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    public PointD ToCard(Point screen) => new((screen.X - _pan.X) / _zoom, (screen.Y - _pan.Y) / _zoom);

    public Point ToScreen(PointD card) => new((card.X * _zoom) + _pan.X, (card.Y * _zoom) + _pan.Y);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourcesProperty && this.IsAttachedToVisualTree())
        {
            Follow(Sources?.Live);
        }

        if (change.Property == SessionProperty || change.Property == ShowsGuidesProperty || change.Property == GuidesLockedProperty)
        {
            // The session decides what a press picks and what snaps; it hears the view settings from here.
            if (Session is { } shown)
            {
                shown.GuidesShown = ShowsGuides;
                shown.GuidesLocked = GuidesLocked;
            }
        }

        if (change.Property == SessionProperty)
        {
            if (change.OldValue is DesignSession old)
            {
                old.Changed -= OnSessionChanged;
            }

            if (change.NewValue is DesignSession session)
            {
                session.Changed += OnSessionChanged;
            }

            _fitted = false;
        }
        else if (change.Property == BoundsProperty && !_fitted)
        {
            FitCard();
        }
        else if (change.Property == DrawingProperty && (!_fitted || (change.NewValue is DisplayList now && change.OldValue is DisplayList was && was.Size != now.Size)))
        {
            FitCard();
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) => InvalidateVisual();

    private LiveLooks? _live;

    // Paints again when a look this canvas shows a stand-in for has been drawn in full.
    private void Follow(LiveLooks? live)
    {
        if (ReferenceEquals(_live, live))
        {
            return;
        }

        if (_live is { } before)
        {
            before.Refined -= OnRefined;
            before.Forget(this);
        }

        _live = live;
        if (live is not null)
        {
            live.Refined += OnRefined;
        }
    }

    // Raised on whichever thread drew it.
    private void OnRefined(object? sender, EventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(Sources?.Live);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Follow(null);
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(Background ?? Brushes.Black, area);
        DrawDots(context, area);
        if (Drawing is not { } drawing)
        {
            return;
        }

        SKColor? paper = ArtboardFilled && Artboard is ISolidColorBrush solid
            ? new SKColor(solid.Color.R, solid.Color.G, solid.Color.B, solid.Color.A)
            : null;
        SKColor? veil = IsolatedDrawing is not null && Background is ISolidColorBrush ground
            ? new SKColor(ground.Color.R, ground.Color.G, ground.Color.B, (byte)Math.Round(255 * IsolationVeil))
            : null;
        context.Custom(new DrawCard(this, area, drawing, Sources ?? CardSources.None, _zoom, _pan, paper, ShowsPasteboard && ReachesPastCard(drawing, Sources ?? CardSources.None), IsolatedDrawing, veil));
        DrawRulerGuides(context);
        DrawGuides(context, drawing);
        DrawMarkers(context);
        // In isolation mode the bar across the top names the template instead.
        if (Label is { } label && IsolatedDrawing is null)
        {
            var text = new FormattedText(label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, LabelBrush ?? Brushes.Gray);
            var corner = ToScreen(new PointD(-drawing.Bleed.Points, -drawing.Bleed.Points));
            context.DrawText(text, new Point(corner.X, corner.Y - text.Height - 6));
        }

        DrawSelection(context);
        DrawSpread(context);
        DrawGradient(context);
        DrawPaths(context);
        DrawRulers(context, area);
    }

    // Smart selection: a handle in each gap of evenly spaced selected layers, and a dot on each layer to move it along
    // the row, as Figma's. Not while dragging: the gaps show as measurements then.
    private void DrawSpread(DrawingContext context)
    {
        if (Session is not { IsDragging: false, Spread: { } spread })
        {
            return;
        }

        var accent = AccentBrush ?? Brushes.Lime;
        var ground = Background ?? Brushes.Black;
        var across = spread.Axis == SpreadAxis.Across;
        foreach (var handle in spread.GapHandles)
        {
            var at = ToScreen(handle);
            var pill = across ? new Rect(at.X - 2, at.Y - 8, 4, 16) : new Rect(at.X - 8, at.Y - 2, 16, 4);
            context.DrawRectangle(accent, new Pen(ground, 1), pill, 2, 2);
        }

        var outline = new Pen(accent, 1.5);
        foreach (var box in spread.Boxes)
        {
            context.DrawEllipse(ground, outline, ToScreen(box.Centre), 4, 4);
        }
    }

    // The Gradient tool's handles, as Illustrator's gradient annotator: the line from start to end, drawn light over dark
    // so it shows on any colour; a round start (a radial gradient's centre, with its edge dashed round it), a square end;
    // a square in each colour along the line, and a diamond at each midpoint.
    private void DrawGradient(DrawingContext context)
    {
        if (Session is not { Gradient: { } gradient } session)
        {
            return;
        }

        var accent = AccentBrush ?? Brushes.Lime;
        var ground = Background ?? Brushes.Black;
        var dark = new Pen(ground, 3);
        var light = new Pen(accent, 1.25);
        var (start, end) = (ToScreen(gradient.Start), ToScreen(gradient.End));
        if (gradient.Ring.Count > 1)
        {
            var ring = new StreamGeometry();
            using (var g = ring.Open())
            {
                g.BeginFigure(ToScreen(gradient.Ring[0]), false);
                foreach (var p in gradient.Ring.Skip(1))
                {
                    g.LineTo(ToScreen(p));
                }

                g.EndFigure(true);
            }

            context.DrawGeometry(null, dark, ring);
            context.DrawGeometry(null, new Pen(accent, 1.25, new DashStyle([4, 3], 0)), ring);
        }

        context.DrawLine(dark, start, end);
        context.DrawLine(light, start, end);

        var outline = new Pen(ground, 1);
        foreach (var (at, stop) in gradient.StopPoints.Zip(gradient.Stops))
        {
            var c = ScreenColours.ToSrgb(session.Resolve(stop.Colour), stop.Opacity);
            var colour = new SolidColorBrush(Color.FromArgb((byte)Math.Round(c.Alpha * 255), (byte)Math.Round(c.Red * 255), (byte)Math.Round(c.Green * 255), (byte)Math.Round(c.Blue * 255)));
            var box = new Rect(ToScreen(at) - new Point(5, 5), new Size(10, 10));
            context.DrawRectangle(accent, outline, box.Inflate(1.5));
            context.DrawRectangle(colour, outline, box);
        }

        foreach (var at in gradient.MidpointPoints.Select(ToScreen))
        {
            var diamond = new StreamGeometry();
            using (var g = diamond.Open())
            {
                g.BeginFigure(at + new Point(0, -4.5), true);
                g.LineTo(at + new Point(4.5, 0));
                g.LineTo(at + new Point(0, 4.5));
                g.LineTo(at + new Point(-4.5, 0));
                g.EndFigure(true);
            }

            context.DrawGeometry(accent, outline, diamond);
        }

        context.DrawEllipse(ground, new Pen(accent, 1.5), start, 4, 4);
        context.DrawRectangle(ground, new Pen(accent, 1.5), new Rect(end - new Point(3.5, 3.5), new Size(7, 7)));
    }

    // Over a part of a spread a press would take: a gap's handle, or a layer's dot.
    private Cursor? SpreadCursor(DesignSession session, Point position)
    {
        if (session.Spread is not { } spread)
        {
            return null;
        }

        var point = ToCard(position);
        var near = Reach * 2;
        static double Apart(PointD a, PointD b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
        if (spread.GapHandles.Any(h => Apart(h, point) <= near))
        {
            return new Cursor(spread.Axis == SpreadAxis.Across ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        }

        return spread.Boxes.Any(b => Apart(b.Centre, point) <= near)
            ? new Cursor(StandardCursorType.Hand)
            : null;
    }

    // The template's ruler guides, right across the canvas.
    private void DrawRulerGuides(DrawingContext context)
    {
        if (!ShowsGuides || Session?.Template.Guides is not { Count: > 0 } guides)
        {
            return;
        }

        using var faded = context.PushOpacity(GuideOpacity);
        var pen = new Pen(GuideBrush ?? Brushes.Cyan, 1);
        foreach (var guide in guides)
        {
            if (guide.Axis == GuideAxis.Vertical)
            {
                var x = Snap(ToScreen(new PointD(guide.At.Points, 0)).X);
                context.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
            }
            else
            {
                var y = Snap(ToScreen(new PointD(0, guide.At.Points)).Y);
                context.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
            }
        }
    }

    // Rulers along the top and left, in millimetres from the trim's top-left corner, as the panels measure. A label every
    // step that leaves room for its number, with finer ticks between.
    private void DrawRulers(DrawingContext context, Rect area)
    {
        if (!ShowsRulers || Drawing is null)
        {
            return;
        }

        var ground = RulerBrush ?? Brushes.Black;
        var ink = LabelBrush ?? Brushes.Gray;
        var tick = new Pen(ink, 1);
        var edge = new Pen(DotBrush ?? Brushes.DimGray, 1);
        context.FillRectangle(ground, new Rect(0, 0, area.Width, RulerWidth));
        context.FillRectangle(ground, new Rect(0, 0, RulerWidth, area.Height));
        context.DrawLine(edge, new Point(0, RulerWidth - 0.5), new Point(area.Width, RulerWidth - 0.5));
        context.DrawLine(edge, new Point(RulerWidth - 0.5, 0), new Point(RulerWidth - 0.5, area.Height));

        var pixelsPerMm = _zoom * Length.Millimetre(1).Points;
        var (step, divisions) = new (double Step, int Divisions)[] { (1, 2), (2, 2), (5, 5), (10, 10), (20, 4), (50, 5), (100, 10), (200, 4), (500, 5) }
            .FirstOrDefault(s => s.Step * pixelsPerMm >= 44, (1000, 10));
        var origin = ToScreen(new PointD(0, 0));
        foreach (var vertical in new[] { false, true })
        {
            var (from, length) = vertical ? (origin.Y, area.Height) : (origin.X, area.Width);
            var first = Math.Floor((RulerWidth - from) / pixelsPerMm / step) * step;
            for (var mm = first; (mm * pixelsPerMm) + from <= length; mm += step / divisions)
            {
                var at = Snap((mm * pixelsPerMm) + from);
                if (at < RulerWidth)
                {
                    continue;
                }

                var major = Math.Abs(Math.IEEERemainder(mm, step)) < step / divisions / 2;
                var half = !major && divisions % 2 == 0 && Math.Abs(Math.IEEERemainder(mm, step / 2)) < step / divisions / 2;
                var size = major ? RulerWidth : half ? RulerWidth * 0.45 : RulerWidth * 0.25;
                if (vertical)
                {
                    context.DrawLine(tick, new Point(RulerWidth - size, at), new Point(RulerWidth, at));
                }
                else
                {
                    context.DrawLine(tick, new Point(at, RulerWidth - size), new Point(at, RulerWidth));
                }

                if (!major)
                {
                    continue;
                }

                var label = new FormattedText(Math.Round(mm).ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 9, ink);
                if (vertical)
                {
                    // Read from below, as Illustrator's left ruler.
                    using (context.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(2, at - 3)))
                    {
                        context.DrawText(label, new Point(0, 0));
                    }
                }
                else
                {
                    context.DrawText(label, new Point(at + 3, 1));
                }
            }
        }

        context.FillRectangle(ground, new Rect(0, 0, RulerWidth, RulerWidth));
        context.DrawLine(edge, new Point(RulerWidth - 0.5, 0), new Point(RulerWidth - 0.5, RulerWidth));
        context.DrawLine(edge, new Point(0, RulerWidth - 0.5), new Point(RulerWidth, RulerWidth - 0.5));
    }

    // Whether a point on the control lies on a ruler (or the corner where they meet).
    private bool OnRuler(Point point) => ShowsRulers && (point.X < RulerWidth || point.Y < RulerWidth);

    // The anchors of paths being drawn or edited, with the handles of the one in hand.
    private void DrawPaths(DrawingContext context)
    {
        if (Session is not { } session)
        {
            return;
        }

        var accent = AccentBrush ?? Brushes.Lime;
        var line = new Pen(accent, 1);
        var anchors = session.SelectedAnchors.ToHashSet();
        var hot = _under;

        // Lines picked with direct selection are drawn over the path, in the accent.
        var paths = session.EditablePaths;
        foreach (var picked in session.SelectedLines)
        {
            if (paths.FirstOrDefault(p => p.Layer == picked.Layer).Figures is { } figures)
            {
                var ends = figures[picked.Figure].Anchors;
                DrawPiece(context, ends[picked.Index], ends[(picked.Index + 1) % ends.Count], new Pen(accent, 2.5));
            }
        }

        DrawSymmetry(context, session, line, accent);
        foreach (var handle in session.ShownHandles)
        {
            DrawHandle(context, handle.From, handle.At, line, accent, hot == (handle.At, true));
        }

        foreach (var (layer, figures) in paths)
        {
            for (var f = 0; f < figures.Count; f++)
            {
                for (var i = 0; i < figures[f].Anchors.Count; i++)
                {
                    var picked = anchors.Contains(new AnchorRef(layer, f, i));
                    DrawAnchor(context, figures[f].Anchors[i].At, line, picked ? accent : Background ?? Brushes.Black, hot == (figures[f].Anchors[i].At, false));
                }
            }
        }

        if (session.PenAnchors is not { Count: > 0 } pen)
        {
            if (hot is { IsHandle: false } && session.Tool.IsPenGroup())
            {
                DrawAnchor(context, hot.Value.At, line, Background ?? Brushes.Black, hot: true); // an end of a path that isn't selected
            }

            return;
        }

        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            g.BeginFigure(ToScreen(pen[0].At), false);
            for (var i = 1; i < pen.Count; i++)
            {
                Segment(g, pen[i - 1], pen[i]);
            }

            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(accent, 1.5), outline);
        foreach (var reflection in session.PenReflections)
        {
            using (context.PushOpacity(OtherSide))
            {
                DrawReflected(context, pen, reflection, new Pen(accent, 1.5));
                if (session.PenPreview is { } twin)
                {
                    DrawReflected(context, [twin.From, twin.To], reflection, new Pen(accent, 1));
                }

                foreach (var anchor in pen)
                {
                    DrawAnchor(context, reflection.Apply(anchor.At), line, Background ?? Brushes.Black, false);
                }
            }
        }

        if (session.PenPreview is { } next)
        {
            // The piece the next click would make, curving as it would.
            DrawPiece(context, next.From, next.To, new Pen(accent, 1));
        }

        foreach (var handle in session.PenHandles)
        {
            DrawHandle(context, handle.From, handle.At, line, accent, hot == (handle.At, true));
        }

        foreach (var anchor in pen)
        {
            DrawAnchor(context, anchor.At, line, anchor == pen[^1] ? accent : Background ?? Brushes.Black, hot == (anchor.At, false));
        }
    }

    // How strongly the other side of a symmetrical path shows: quieter than the side it is worked out from.
    private const double OtherSide = 0.55;

    // Symmetrical paths: their axes, and the points and handles of the other side, where they can be taken hold of too.
    private void DrawSymmetry(DrawingContext context, DesignSession session, Pen line, IBrush accent)
    {
        var axis = new Pen(accent, 1, new DashStyle([6, 4], 0));
        foreach (var (from, to) in session.PenAxes)
        {
            using (context.PushOpacity(OtherSide))
            {
                context.DrawLine(axis, ToScreen(from), ToScreen(to));
            }
        }

        foreach (var each in session.SymmetryLines(Reach))
        {
            context.DrawLine(axis, ToScreen(each.From), ToScreen(each.To));
            if (session.Tool == DesignTool.DirectSelect)
            {
                DrawGrip(context, ToScreen(each.From), line, accent);
            }
        }

        using var quiet = context.PushOpacity(OtherSide);
        var paths = session.EditablePaths;
        var picked = session.SelectedAnchors.ToHashSet();
        foreach (var (layer, reflection) in session.EditableReflections)
        {
            foreach (var handle in session.ShownHandles.Where(h => h.Anchor.Layer == layer))
            {
                var (from, at) = (reflection.Apply(handle.From), reflection.Apply(handle.At));
                DrawHandle(context, from, at, line, accent, _under is { IsHandle: true } hot && Same(hot.At, at));
            }

            var figures = paths.First(p => p.Layer == layer).Figures;
            for (var f = 0; f < figures.Count; f++)
            {
                for (var i = 0; i < figures[f].Anchors.Count; i++)
                {
                    var at = reflection.Apply(figures[f].Anchors[i].At);
                    DrawAnchor(context, at, line, picked.Contains(new AnchorRef(layer, f, i)) ? accent : Background ?? Brushes.Black, _under is { IsHandle: false } hot && Same(hot.At, at));
                }
            }
        }

        static bool Same(PointD a, PointD b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1e-6;
    }

    // What an axis is dragged by: a diamond at its near end.
    private void DrawGrip(DrawingContext context, Point at, Pen line, IBrush accent)
    {
        var diamond = new StreamGeometry();
        using (var g = diamond.Open())
        {
            g.BeginFigure(new Point(at.X, at.Y - 6), true);
            g.LineTo(new Point(at.X + 6, at.Y));
            g.LineTo(new Point(at.X, at.Y + 6));
            g.LineTo(new Point(at.X - 6, at.Y));
            g.EndFigure(true);
        }

        context.DrawGeometry(_axisUnder ? accent : Background ?? Brushes.Black, new Pen(line.Brush, 1.5), diamond);
    }

    private void DrawReflected(DrawingContext context, IReadOnlyList<Anchor> anchors, Affine reflection, Pen pen)
    {
        for (var i = 1; i < anchors.Count; i++)
        {
            DrawPiece(context, anchors[i - 1].Map(reflection.Apply), anchors[i].Map(reflection.Apply), pen);
        }
    }

    private void DrawPiece(DrawingContext context, Anchor from, Anchor to, Pen pen)
    {
        var piece = new StreamGeometry();
        using (var g = piece.Open())
        {
            g.BeginFigure(ToScreen(from.At), false);
            Segment(g, from, to);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, piece);
    }

    private void Segment(StreamGeometryContext g, Anchor from, Anchor to)
    {
        if (from.Out == from.At && to.In == to.At)
        {
            g.LineTo(ToScreen(to.At));
        }
        else
        {
            g.CubicBezierTo(ToScreen(from.Out), ToScreen(to.In), ToScreen(to.At));
        }
    }

    // A point or handle under the pointer is drawn larger, so it's plain what a press would take.
    private void DrawHandle(DrawingContext context, PointD anchor, PointD handle, Pen line, IBrush fill, bool hot)
    {
        var h = ToScreen(handle);
        var radius = hot ? 4.5 : 3;
        context.DrawLine(line, ToScreen(anchor), h);
        context.DrawEllipse(fill, null, h, radius, radius);
    }

    private void DrawAnchor(DrawingContext context, PointD at, Pen line, IBrush fill, bool hot)
    {
        var p = ToScreen(at);
        var half = hot ? 5 : 3;
        context.DrawRectangle(fill, hot ? new Pen(line.Brush, 2) : line, new Rect(Snap(p.X) - half, Snap(p.Y) - half, half * 2, half * 2));
    }

    private void DrawDots(DrawingContext context, Rect area)
    {
        // A dot every 5 mm on the card's grid, when they are far enough apart to read as a grid.
        var step = 5 * 72 / 25.4 * _zoom;
        while (step < 12)
        {
            step *= 2;
        }

        var brush = DotBrush ?? Brushes.DimGray;
        var (x0, y0) = (_pan.X % step, _pan.Y % step);
        for (var x = x0; x < area.Width; x += step)
        {
            for (var y = y0; y < area.Height; y += step)
            {
                context.FillRectangle(brush, new Rect(x - 0.5, y - 0.5, 1.2, 1.2));
            }
        }
    }

    private void DrawGuides(DrawingContext context, DisplayList drawing)
    {
        var (w, h) = (drawing.Size.Width.Points, drawing.Size.Height.Points);
        var guide = GuideBrush ?? Brushes.Cyan;
        var bleed = drawing.Bleed.Points;
        // The artboard's edge: in its own colour when it is only an outline, quiet beside a filled sheet.
        var trim = new Pen(ArtboardFilled ? LabelBrush ?? Brushes.Gray : Artboard, 1);
        var dashed = new Pen(guide, 1, new DashStyle([4, 3], 0));
        Box(context, trim, -bleed, -bleed, w + (2 * bleed), h + (2 * bleed));
        Box(context, new Pen(guide, 1), 0, 0, w, h);
        if (Session?.Template.SafeMargin.Points is { } safe and > 0)
        {
            Box(context, dashed, safe, safe, w - (2 * safe), h - (2 * safe));
        }
    }

    // Frames whose font is missing and pictures whose file is gone get a caution outline; frames with words that
    // don't fit get a plus at the bottom-right corner, as in Illustrator. All stay the same size on screen, whatever
    // the zoom.
    private void DrawMarkers(DrawingContext context)
    {
        const double Size = 9;
        var sources = Sources ?? CardSources.None;
        var caution = new Pen(CautionBrush ?? Brushes.Orange, 1.5, new DashStyle([4, 2], 0));
        foreach (var missing in sources.MissingPictures)
        {
            Outline(context, caution, Corners(missing.Placement, missing.Picture.Width.Points, missing.Picture.Height.Points));
        }

        foreach (var missing in sources.MissingArt)
        {
            Outline(context, caution, Corners(missing.Placement, missing.Art.Width.Points, missing.Art.Height.Points));
        }

        foreach (var (frame, set) in sources.Frames)
        {
            var screen = Corners(frame.Placement, frame.Text.Width.Points, frame.Text.Height.Points);
            if (set.FontMissing)
            {
                Outline(context, caution, screen);
            }

            if (set.Overset)
            {
                var problem = ProblemBrush ?? Brushes.Red;
                var corner = screen[2];
                var box = new Rect(Math.Round(corner.X - Size) + 0.5, Math.Round(corner.Y - Size) + 0.5, Size, Size);
                context.FillRectangle(Background ?? Brushes.Black, box);
                context.DrawRectangle(null, new Pen(problem, 1), box);
                var plus = new Pen(problem, 1);
                context.DrawLine(plus, new Point(box.X + 2, box.Center.Y), new Point(box.Right - 2, box.Center.Y));
                context.DrawLine(plus, new Point(box.Center.X, box.Y + 2), new Point(box.Center.X, box.Bottom - 2));
            }
        }
    }

    /// <summary>A box's corners on screen, clockwise from its top-left, placed on the card by <paramref name="placement"/>.</summary>
    private Point[] Corners(Affine placement, double w, double h)
    {
        PointD[] corners = [new(0, 0), new(w, 0), new(w, h), new(0, h)];
        return [.. corners.Select(c => ToScreen(placement.Apply(c)))];
    }

    private static void Outline(DrawingContext context, Pen pen, Point[] corners)
    {
        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            g.BeginFigure(corners[0], false);
            foreach (var p in corners.Skip(1))
            {
                g.LineTo(p);
            }

            g.EndFigure(true);
        }

        context.DrawGeometry(null, pen, outline);
    }

    private void Box(DrawingContext context, Pen pen, double x, double y, double w, double h)
    {
        var a = ToScreen(new PointD(x, y));
        var b = ToScreen(new PointD(x + w, y + h));
        context.DrawRectangle(null, pen, new Rect(Snap(a.X), Snap(a.Y), Math.Round(b.X - a.X), Math.Round(b.Y - a.Y)));
    }

    private static double Snap(double v) => Math.Round(v) + 0.5;

    private static void Cross(DrawingContext context, Pen pen, Point at)
    {
        const double Arm = 3;
        context.DrawLine(pen, new Point(at.X - Arm, at.Y - Arm), new Point(at.X + Arm, at.Y + Arm));
        context.DrawLine(pen, new Point(at.X - Arm, at.Y + Arm), new Point(at.X + Arm, at.Y - Arm));
    }

    // A distance, as Figma shows one: a line with a tick at each end, and its length in millimetres on a small tag.
    private void DrawMeasure(DrawingContext context, Pen pen, IBrush accent, Measure measure)
    {
        const double Tick = 4;
        var (a, b) = (ToScreen(measure.From), ToScreen(measure.To));
        var level = Math.Abs(a.Y - b.Y) < Math.Abs(a.X - b.X);
        (a, b) = level ? (new Point(a.X, Snap(a.Y)), new Point(b.X, Snap(a.Y))) : (new Point(Snap(a.X), a.Y), new Point(Snap(a.X), b.Y));
        context.DrawLine(pen, a, b);
        foreach (var end in new[] { a, b })
        {
            context.DrawLine(pen, level ? new Point(end.X, end.Y - Tick) : new Point(end.X - Tick, end.Y), level ? new Point(end.X, end.Y + Tick) : new Point(end.X + Tick, end.Y));
        }

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var text = new FormattedText(LengthText.Format(Length.From(Math.Round(Length.From(measure.Length, LengthUnit.Point).Millimetres, 1), LengthUnit.Millimetre), LengthUnit.Millimetre, culture), culture, FlowDirection.LeftToRight, Typeface.Default, 10, Background ?? Brushes.Black);
        var middle = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var tag = level
            ? new Rect(middle.X - (text.Width / 2) - 3, middle.Y + 5, text.Width + 6, text.Height + 2)
            : new Rect(middle.X + 6, middle.Y - (text.Height / 2) - 1, text.Width + 6, text.Height + 2);
        context.DrawRectangle(accent, null, tag, 2, 2);
        context.DrawText(text, new Point(tag.X + 3, tag.Y + 1));
    }

    private void DrawSelection(DrawingContext context)
    {
        if (Session is not { } session)
        {
            return;
        }

        var accent = AccentBrush ?? Brushes.Lime;
        var pen = new Pen(accent, 1);
        if (session.Guides is { } snap)
        {
            var guidePen = new Pen(accent, 1, new DashStyle([2, 2], 0));
            if (snap.LineX is { } x)
            {
                var sx = Snap(ToScreen(new PointD(x, 0)).X);
                context.DrawLine(guidePen, new Point(sx, 0), new Point(sx, Bounds.Height));
            }

            if (snap.LineY is { } y)
            {
                var sy = Snap(ToScreen(new PointD(0, y)).Y);
                context.DrawLine(guidePen, new Point(0, sy), new Point(Bounds.Width, sy));
            }

            foreach (var link in snap.Links)
            {
                // A point lined up with another: a line between them, a small cross at each end.
                var (a, b) = (ToScreen(link.From), ToScreen(link.To));
                context.DrawLine(guidePen, a, b);
                Cross(context, pen, a);
                Cross(context, pen, b);
            }

            foreach (var measure in snap.Measures)
            {
                DrawMeasure(context, pen, accent, measure);
            }
        }

        if (session.Marquee is { } m)
        {
            var a = ToScreen(new PointD(m.X, m.Y));
            var b = ToScreen(new PointD(m.Right, m.Bottom));
            context.DrawRectangle(null, new Pen(accent, 1, new DashStyle([3, 3], 0)), new Rect(a, b));
        }

        if (session.Frame is not { } frame)
        {
            return;
        }

        var corners = frame.Corners.Select(ToScreen).ToList();
        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            g.BeginFigure(corners[0], false);
            foreach (var c in corners.Skip(1))
            {
                g.LineTo(c);
            }

            g.EndFigure(true);
        }

        context.DrawGeometry(null, pen, outline);

        // The Gradient tool doesn't resize; its own handles take their place, as in Illustrator.
        if (!frame.CanResize || Session?.Tool == DesignTool.Gradient)
        {
            return;
        }

        foreach (var (_, at) in frame.Grips())
        {
            var p = ToScreen(at);
            context.DrawRectangle(Background ?? Brushes.Black, pen, new Rect(p.X - (GripSize / 2), p.Y - (GripSize / 2), GripSize, GripSize));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsMiddleButtonPressed || (_spaceHeld && point.Properties.IsLeftButtonPressed))
        {
            _panFrom = point.Position;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // Out of a ruler drags a new guide: from the top one, a guide across; from the left one, a guide up and down.
        if (point.Properties.IsLeftButtonPressed && OnRuler(point.Position))
        {
            var (x, y) = (point.Position.X, point.Position.Y);
            if (Session is { } guiding && ShowsGuides && (x >= RulerWidth || y >= RulerWidth))
            {
                guiding.PressGuide(null, y < RulerWidth ? GuideAxis.Horizontal : GuideAxis.Vertical, ToCard(point.Position));
                e.Pointer.Capture(this);
            }

            e.Handled = true;
            return;
        }

        if (point.Properties.IsLeftButtonPressed && e.ClickCount == 2 && DoubleClicked is { } edit
            && (Session is null || Session.Tool == DesignTool.Select))
        {
            Session?.Cancel();
            edit(this, ToCard(point.Position));
            e.Handled = true;
            return;
        }

        if (point.Properties.IsLeftButtonPressed && Session is { } session)
        {
            session.Press(ToCard(point.Position), Keys(e.KeyModifiers), Reach);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        _lastPointer = position;
        if (_panFrom is { } from)
        {
            _pan += position - from;
            _panFrom = position;
            ViewMoved();
            return;
        }

        if (Session is not { } session)
        {
            return;
        }

        LightUp(e.KeyModifiers);
        if (session.IsDragging)
        {
            session.DragTo(ToCard(position), Keys(e.KeyModifiers), Reach);
        }
        else if (session.Tool.IsPenGroup())
        {
            ShowPen(e.KeyModifiers);
        }
        else if (OnRuler(position))
        {
            Cursor = Cursor.Default;
        }
        else if (session.Gradient is { } gradient && gradient.PartAt(ToCard(position), Reach * 1.5) is not null)
        {
            Cursor = new Cursor(StandardCursorType.Hand);
        }
        else if (SpreadCursor(session, position) is { } spreadCursor)
        {
            Cursor = spreadCursor;
        }
        else if (session.Tool is DesignTool.Select or DesignTool.DirectSelect && session.GripAt(ToCard(position), Reach) == Grip.None
            && session.GuideAt(ToCard(position), Reach) is { } guide)
        {
            // Over a guide that a press would pick up.
            Cursor = new Cursor(session.Template.Guides[guide].Axis == GuideAxis.Vertical ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        }
        else if (session.SymmetryLineAt(ToCard(position), Reach) is { } symmetry)
        {
            Cursor = new Cursor(symmetry.Axis == MirrorAxes.LeftRight ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        }
        else if (session.PathPartAt(ToCard(position), Reach) is var part && part != PathPart.None)
        {
            // Direct selection over a path: a point or handle to move, or a piece of it to bend.
            Cursor = new Cursor(part == PathPart.Segment ? StandardCursorType.Hand : StandardCursorType.SizeAll);
        }
        else
        {
            Cursor = CursorFor(session.Tool == DesignTool.Select ? session.GripAt(ToCard(position), Reach) : Grip.None, session.Tool);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // Finish first: letting go of the pointer counts as losing it, which cancels an unfinished drag.
        if (_panFrom is not null)
        {
            _panFrom = null;
        }
        else
        {
            Session?.Release(overRuler: OnRuler(e.GetPosition(this)));
        }

        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _panFrom = null;
        if (Session is { IsDragging: true } session)
        {
            session.Cancel();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            ZoomBy(Math.Pow(1.2, e.Delta.Y), e.GetPosition(this));
        }
        else
        {
            var delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? new Vector(e.Delta.Y, e.Delta.X) : e.Delta;
            _pan += delta * 40;
            ViewMoved();
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ShowPen(e.KeyModifiers);
        if (e.Key == Key.Space)
        {
            _spaceHeld = true;
            Cursor = new Cursor(StandardCursorType.Hand);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        ShowPen(e.KeyModifiers);
        if (e.Key == Key.Space)
        {
            _spaceHeld = false;
            Cursor = Cursor.Default;
            e.Handled = true;
            return;
        }

        base.OnKeyUp(e);
    }

    // How far from a grip still grabs it: a few screen pixels, whatever the zoom.
    private double Reach => 5 / _zoom;

    private DragKeys Keys(KeyModifiers modifiers) =>
        (modifiers.HasFlag(KeyModifiers.Shift) ? DragKeys.Shift : DragKeys.None)
        | (modifiers.HasFlag(KeyModifiers.Alt) ? DragKeys.Alt : DragKeys.None)
        | (modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta) ? DragKeys.Ctrl : DragKeys.None)
        | (_spaceHeld ? DragKeys.Space : DragKeys.None);

    private static Cursor CursorFor(Grip grip, DesignTool tool) => tool == DesignTool.Select && grip == Grip.Rotate ? RotateCursor.Value : new(tool != DesignTool.Select ? StandardCursorType.Cross : grip switch
    {
        Grip.Top or Grip.Bottom => StandardCursorType.SizeNorthSouth,
        Grip.Left or Grip.Right => StandardCursorType.SizeWestEast,
        Grip.TopLeft or Grip.BottomRight => StandardCursorType.TopLeftCorner,
        Grip.TopRight or Grip.BottomLeft => StandardCursorType.TopRightCorner,
        Grip.Rotate => StandardCursorType.Hand,
        Grip.Body => StandardCursorType.SizeAll,
        _ => StandardCursorType.Arrow,
    });

    // With the pen and the tools under it, the pointer shows what a click would do where it is, as Illustrator's, and so does the
    // line to the next point: Ctrl, Alt and Shift change that without the pointer moving.
    private void ShowPen(KeyModifiers modifiers)
    {
        if (Session is { IsDragging: false } session && session.Tool.IsPenGroup() && _lastPointer is { } at && !_spaceHeld)
        {
            session.Hover(ToCard(at), Keys(modifiers), Reach);
            Cursor = PenCursors.Value[session.PenActionAt(ToCard(at), Keys(modifiers), Reach)];
            LightUp(modifiers);
        }
    }

    // Lights up the point or handle under the pointer, except while something is dragged.
    private void LightUp(KeyModifiers modifiers)
    {
        var under = Session is { IsDragging: false } session && _lastPointer is { } at ? session.PartUnder(ToCard(at), Keys(modifiers), Reach) : null;
        var axis = Session is { IsDragging: true } ? _axisUnder : Session is { } idle && _lastPointer is { } place && under is null && idle.SymmetryLineAt(ToCard(place), Reach) is not null;
        if (under != _under || axis != _axisUnder)
        {
            (_under, _axisUnder) = (under, axis);
            InvalidateVisual();
        }
    }

    private static readonly Lazy<IReadOnlyDictionary<PenAction, Cursor>> PenCursors = new(() =>
        Enum.GetValues<PenAction>().ToDictionary(a => a, a => a switch
        {
            PenAction.DirectSelect or PenAction.End or PenAction.Adjust or PenAction.None => new Cursor(StandardCursorType.Arrow),
            PenAction.Cut => new Cursor(StandardCursorType.Cross),
            _ => MakePenCursor(a),
        }));

    // A pen nib, its tip the pointer's hot spot, with a mark beside it: + adds a point, − deletes one, o closes the
    // path, / carries an open path on, a link joins two, ^ converts a point, * starts a new path. Black edged with white.
    private static Cursor MakePenCursor(PenAction action)
    {
        try
        {
            const int size = 32;
            using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            using var nib = new SKPath();
            nib.MoveTo(2, 2);
            nib.LineTo(13, 6);
            nib.LineTo(17, 13);
            nib.LineTo(13, 17);
            nib.LineTo(6, 13);
            nib.Close();
            nib.MoveTo(14, 18);
            nib.LineTo(18, 14);
            nib.LineTo(21, 17);
            nib.LineTo(17, 21);
            nib.Close();
            using var mark = new SKPath();
            switch (action)
            {
                case PenAction.AddAnchor:
                    mark.MoveTo(22, 26);
                    mark.LineTo(30, 26);
                    mark.MoveTo(26, 22);
                    mark.LineTo(26, 30);
                    break;
                case PenAction.DeleteAnchor:
                    mark.MoveTo(22, 26);
                    mark.LineTo(30, 26);
                    break;
                case PenAction.Close:
                    mark.AddCircle(26, 26, 3.5f);
                    break;
                case PenAction.Continue:
                    mark.MoveTo(23, 29);
                    mark.LineTo(29, 23);
                    break;
                case PenAction.Join:
                    mark.MoveTo(22, 29);
                    mark.LineTo(27, 24);
                    mark.AddCircle(28, 23, 2.2f);
                    break;
                case PenAction.Convert or PenAction.DropHandle or PenAction.Bend or PenAction.MoveHandle:
                    mark.MoveTo(22, 29);
                    mark.LineTo(26, 23);
                    mark.LineTo(30, 29);
                    break;
                case PenAction.Start:
                    mark.MoveTo(22, 26);
                    mark.LineTo(30, 26);
                    mark.MoveTo(24, 23);
                    mark.LineTo(28, 29);
                    mark.MoveTo(28, 23);
                    mark.LineTo(24, 29);
                    break;
            }

            foreach (var (colour, width) in new[] { (SKColors.White, 4f), (SKColors.Black, 1.6f) })
            {
                using var line = new SKPaint { Color = colour, StrokeWidth = width, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
                canvas.DrawPath(nib, line);
                canvas.DrawPath(mark, line);
            }

            using var fill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(nib, fill);
            using var outline = new SKPaint { Color = SKColors.Black, StrokeWidth = 1.6f, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawPath(nib, outline);
            canvas.DrawLine(2, 2, 9, 9, outline); // the nib's slit
            canvas.DrawCircle(10.5f, 10.5f, 1.3f, outline);

            using var image = surface.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream(png.ToArray());
            return new Cursor(new Avalonia.Media.Imaging.Bitmap(stream), new PixelPoint(2, 2));
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or PlatformNotSupportedException)
        {
            return new Cursor(StandardCursorType.Cross);
        }
    }

    // Just outside a corner, the pointer is a curved double arrow, as in Illustrator: systems have no rotate pointer of
    // their own. Black edged with white, like the system's pointers, so it shows on any card.
    private static readonly Lazy<Cursor> RotateCursor = new(MakeRotateCursor);

    private static Cursor MakeRotateCursor()
    {
        try
        {
            const int size = 32;
            using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            using var arc = new SKPath();
            arc.AddArc(new SKRect(6, 6, 26, 26), 215, 200);
            using var heads = new SKPath();
            Head(heads, arc, atStart: true);
            Head(heads, arc, atStart: false);
            foreach (var (colour, width) in new[] { (SKColors.White, 5f), (SKColors.Black, 2f) })
            {
                using var line = new SKPaint { Color = colour, StrokeWidth = width, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Butt };
                canvas.DrawPath(arc, line);
                using var head = new SKPaint { Color = colour, StrokeWidth = width - 2, Style = SKPaintStyle.StrokeAndFill, IsAntialias = true, StrokeJoin = SKStrokeJoin.Miter };
                canvas.DrawPath(heads, head);
            }

            using var image = surface.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream(png.ToArray());
            return new Cursor(new Avalonia.Media.Imaging.Bitmap(stream), new PixelPoint(size / 2, size / 2));
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or PlatformNotSupportedException)
        {
            return new Cursor(StandardCursorType.Hand); // a platform that can't make pointers of its own
        }

        // A small arrowhead at one end of the arc, pointing along it.
        static void Head(SKPath into, SKPath arc, bool atStart)
        {
            using var measure = new SKPathMeasure(arc);
            var at = atStart ? 0 : measure.Length;
            measure.GetPositionAndTangent(at, out var tip, out var along);
            if (atStart)
            {
                along = new SKPoint(-along.X, -along.Y);
            }

            var back = new SKPoint(tip.X - (along.X * 2), tip.Y - (along.Y * 2));
            var side = new SKPoint(-along.Y * 5, along.X * 5);
            into.MoveTo(tip.X + (along.X * 5), tip.Y + (along.Y * 5));
            into.LineTo(back.X + side.X, back.Y + side.Y);
            into.LineTo(back.X - side.X, back.Y - side.Y);
            into.Close();
        }
    }

    // Whether a layer reaches out past the bleed (or nearly, so an outline on the edge counts), so there is something to
    // show on the pasteboard. Most templates have nothing there, and are then drawn once, not twice.
    private bool ReachesPastCard(DisplayList drawing, IRenderSources sources)
    {
        if (Session is not { } session)
        {
            return false;
        }

        const double Near = 3;
        var bleed = drawing.Bleed.Points;
        var (right, bottom) = (drawing.Size.Width.Points + bleed, drawing.Size.Height.Points + bleed);
        bool Past(RectD box) =>
            box.X < -bleed + Near || box.Y < -bleed + Near || box.X + box.Width > right - Near || box.Y + box.Height > bottom - Near;
        var template = session.Template;

        // A look can reach past its layer (a shadow, a glow): what it draws counts, not just the layer's box.
        return template.Layers.Any(layer => Past(LayerGeometry.CardBounds(template, layer.Id)))
            || drawing.Ops.Where(HasLook).Any(op => EffectPictures.Bounds([op], sources) is { } box && Past(box));
    }

    private static bool HasLook(DrawOp op) => op is EffectOp || (op is GroupOp g && g.Children.Any(HasLook));

    /// <summary>
    /// Draws the card with the export renderer, on the render thread, on <paramref name="paper"/> if there is one. With
    /// <paramref name="pasteboard"/>, what lies outside the card shows faded around it, as on Illustrator's pasteboard:
    /// still there to select and drag back, plainly not on the card (export and print stop at the bleed).
    /// </summary>
    private sealed class DrawCard(
        object owner, Rect bounds, DisplayList drawing, CardSources plain, double zoom, Vector pan, SKColor? paper, bool pasteboard, DisplayList? isolated, SKColor? veil)
        : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => false;

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (lease is null)
            {
                return;
            }

            using var skia = lease.Lease();
            using var pass = plain.Live?.Begin(owner);
            var sources = pass is null ? plain : plain.OnCanvas(pass);
            var canvas = skia.SkCanvas;
            var saved = canvas.Save();
            canvas.Translate((float)pan.X, (float)pan.Y);
            canvas.Scale((float)zoom);
            Paint(canvas, drawing, sources, paper, pasteboard);
            if (isolated is not null && veil is { } fade)
            {
                // Everything else fades behind a veil of the canvas's own colour; what is isolated shows over it.
                canvas.RestoreToCount(saved);
                using var paint = new SKPaint { Color = fade };
                canvas.DrawRect(SKRect.Create((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height), paint);
                saved = canvas.Save();
                canvas.Translate((float)pan.X, (float)pan.Y);
                canvas.Scale((float)zoom);
                Paint(canvas, isolated, sources, paper: null, pasteboard);
            }

            canvas.RestoreToCount(saved);
        }
    }

    /// <summary>
    /// Paints the card in card points, as the canvas shows it: on <paramref name="paper"/> if there is one, cut at the
    /// bleed, and with <paramref name="pasteboard"/> what lies outside faded around it.
    /// </summary>
    public static void Paint(SKCanvas canvas, DisplayList drawing, IRenderSources sources, SKColor? paper, bool pasteboard)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(drawing);
        var saved = canvas.Save();
        var bleed = (float)drawing.Bleed.Points;
        var card = SKRect.Create(-bleed, -bleed, (float)drawing.Size.Width.Points + (2 * bleed), (float)drawing.Size.Height.Points + (2 * bleed));
        if (pasteboard)
        {
            canvas.ClipRect(card, SKClipOperation.Difference);
            using var fade = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * PasteboardOpacity)) };
            canvas.SaveLayer(fade);
            SkiaRenderer.Draw(canvas, drawing, sources);
            canvas.RestoreToCount(saved);
            saved = canvas.Save();
        }

        canvas.ClipRect(card);
        if (paper is { } colour)
        {
            canvas.Clear(colour);
        }

        SkiaRenderer.Draw(canvas, drawing, sources);
        canvas.RestoreToCount(saved);
    }
}
