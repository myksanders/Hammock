using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Hammock.App.ViewModels;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.App.Controls;

/// <summary>Where Add node was asked for: the point on screen for the menu, and on the panel for the node.</summary>
internal sealed class AddNodeRequestedEventArgs(Point screen, Point panel) : EventArgs
{
    public Point Screen { get; } = screen;

    public Point Panel { get; } = panel;

    /// <summary>The wire let go over empty space there, for the new node to go on; null when there is none.</summary>
    public WireStart? Wire { get; init; }
}

/// <summary>A node's "?" was pressed.</summary>
internal sealed class NodeHelpRequestedEventArgs(NodeId node, Rect mark) : EventArgs
{
    public NodeId Node { get; } = node;

    /// <summary>Where the "?" is on the control.</summary>
    public Rect Mark { get; } = mark;
}

/// <summary>
/// The node panel's drawing (Phase 5 step 2): a look graph's nodes, ports and wires, custom-drawn. Pans with the middle
/// button, Alt or Space and a drag; zooms with the wheel around the pointer. Dragging from a port draws a wire; from an
/// input with a wire, picks the wire up. Every change goes through <see cref="Editor"/>; this control keeps only the
/// view (pan and zoom) and the drag in progress.
/// </summary>
internal sealed class NodeGraph : Control
{
    public static readonly StyledProperty<NodeEditorViewModel?> EditorProperty =
        AvaloniaProperty.Register<NodeGraph, NodeEditorViewModel?>(nameof(Editor));

    private const double PortRadius = 5;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 2.5;
    private const double DragStart = 3;

    private Vector _pan = new(40, 40);
    private double _zoom = 1;
    private string? _framedKey;
    private Drag _drag = Drag.None;
    private Point _pressed;
    private Point _pointer;
    private Vector _panAtPress;
    private bool _spaceHeld;
    private bool _moved;

    // What of a node's header the pointer is over: its light or its "?".
    private (NodeId Node, HeaderMark Mark)? _hovered;

    private enum HeaderMark
    {
        Help,
        Light,
        Problem,
    }

    // Marks sit at the right of the header, from the right: "?", the light, "!".
    private const double MarkSize = 14;

    // A wire being drawn: from an output (forward) or from an input (backward).
    private (NodeId Node, string Port, bool FromOutput, PortType? Type)? _wire;

    static NodeGraph()
    {
        AffectsRender<NodeGraph>(EditorProperty);
        FocusableProperty.OverrideDefaultValue<NodeGraph>(true);
        ClipToBoundsProperty.OverrideDefaultValue<NodeGraph>(true);
    }

    private enum Drag
    {
        None,
        Pan,
        Move,
        Box,
        Wire,
    }

    public NodeEditorViewModel? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    /// <summary>Shift+A, or a right-click: the view opens Add node there.</summary>
    public event EventHandler<AddNodeRequestedEventArgs>? AddNodeRequested;

    /// <summary>A node's "?" was pressed: the view shows what the node does.</summary>
    public event EventHandler<NodeHelpRequestedEventArgs>? HelpRequested;

    public double Zoom => _zoom;

    public Point ToPanel(Point screen) => new((screen.X - _pan.X) / _zoom, (screen.Y - _pan.Y) / _zoom);

    public Point ToScreen(Point panel) => new((panel.X * _zoom) + _pan.X, (panel.Y * _zoom) + _pan.Y);

    /// <summary>Zooms and pans so every node shows, at no more than 100 %.</summary>
    public void FrameAll()
    {
        if (Editor is not { Boxes.Count: > 0 } editor || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            _pan = new Vector(40, 40);
            _zoom = 1;
            InvalidateVisual();
            return;
        }

        var extent = NodeLayout.Extent(editor.Boxes).Inflate(40);
        _zoom = Math.Clamp(Math.Min(Bounds.Width / extent.Width, Bounds.Height / extent.Height), MinZoom, 1);
        _pan = new Vector(
            (Bounds.Width - (extent.Width * _zoom)) / 2 - (extent.X * _zoom),
            (Bounds.Height - (extent.Height * _zoom)) / 2 - (extent.Y * _zoom));
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorProperty)
        {
            if (change.OldValue is NodeEditorViewModel old)
            {
                old.Changed -= OnEditorChanged;
            }

            if (change.NewValue is NodeEditorViewModel editor)
            {
                editor.Changed += OnEditorChanged;
            }
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.PreviousSize.Width <= 0 || e.PreviousSize.Height <= 0)
        {
            FrameAll();
        }
    }

    private void OnEditorChanged(object? sender, EventArgs e)
    {
        // Another layer, or a group opened or left: show all of it.
        if (Editor is { } editor && editor.ViewKey != _framedKey)
        {
            _framedKey = editor.ViewKey;
            FrameAll();
        }

        InvalidateVisual();
    }

    // --- Drawing ---

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brush("Hammock.Canvas"), bounds);
        DrawDots(context, bounds);
        if (Editor is not { Graph: { } graph } editor)
        {
            return;
        }

        var boxes = editor.Boxes.ToDictionary(b => b.Node.Id);
        using (context.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_pan)))
        {
            foreach (var link in graph.Links)
            {
                if (boxes.TryGetValue(link.From, out var from) && boxes.TryGetValue(link.To, out var to)
                    && from.Output(link.Output) is { } output && to.Input(link.Input) is { } input)
                {
                    var lit = editor.Selected.Contains(link.From) || editor.Selected.Contains(link.To);
                    DrawWire(context, output.Port, input.Port, output.Type ?? input.Type, lit);
                    if (editor.WirePictures.TryGetValue(link, out var picture))
                    {
                        DrawWirePicture(context, output.Port, input.Port, picture);
                    }
                    else if (editor.WireText.TryGetValue(link, out var text))
                    {
                        DrawWireText(context, output.Port, input.Port, text);
                    }
                }
            }

            if (_drag == Drag.Wire && _wire is { } wire && boxes.TryGetValue(wire.Node, out var start))
            {
                var at = (wire.FromOutput ? start.Output(wire.Port) : start.Input(wire.Port))?.Port ?? default;
                var end = Snapped(ToPanel(_pointer)) ?? ToPanel(_pointer);
                DrawWire(context, wire.FromOutput ? at : end, wire.FromOutput ? end : at, wire.Type, lit: true);
            }

            foreach (var box in editor.Boxes)
            {
                DrawNode(context, graph, box, editor.Selected.Contains(box.Node.Id), editor.Problems.ContainsKey(box.Node.Id));
            }
        }

        if (_hovered is { Mark: HeaderMark.Light } light && boxes.TryGetValue(light.Node, out var timed) && editor.TimeTip(light.Node) is { } tip)
        {
            DrawTip(context, tip, ToScreen(MarkAt(timed, HeaderMark.Light).BottomRight), bounds);
        }

        if (_drag == Drag.Box)
        {
            var box = new Rect(_pressed, _pointer).Normalize();
            context.DrawRectangle(new SolidColorBrush(Colors.White, 0.05), new Pen(Brush("Hammock.Accent"), 1), box);
        }
    }

    private void DrawDots(DrawingContext context, Rect bounds)
    {
        var step = 20 * _zoom;
        if (step < 8)
        {
            return;
        }

        var dot = Brush("Hammock.Line");
        for (var x = _pan.X % step; x < bounds.Width; x += step)
        {
            for (var y = _pan.Y % step; y < bounds.Height; y += step)
            {
                context.FillRectangle(dot, new Rect(x, y, 1, 1));
            }
        }
    }

    private void DrawWire(DrawingContext context, Point from, Point to, PortType? type, bool lit)
    {
        var reach = Math.Max(40, Math.Abs(to.X - from.X) / 2);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(from, false);
            g.CubicBezierTo(new Point(from.X + reach, from.Y), new Point(to.X - reach, to.Y), to);
            g.EndFigure(false);
        }

        // Points go along a dotted wire, so that nobody has to tell them by their colour.
        var pen = new Pen(PortBrush(type), lit ? 3 : 2) { LineCap = PenLineCap.Round, DashStyle = type == PortType.Points ? new DashStyle([0.01, 2.5], 0) : null };
        context.DrawGeometry(null, pen, geometry);
    }

    // The picture flowing along a wire, on a checkerboard so what is see-through reads as such.
    private void DrawWirePicture(DrawingContext context, Point from, Point to, Avalonia.Media.Imaging.Bitmap picture)
    {
        if (_zoom < 0.5)
        {
            return;
        }

        // Fitted into the gap between the ports, so it never covers a node; none when there's no room for one.
        var room = Math.Min(Math.Abs(to.X - from.X) - 24, 72);
        var fit = Math.Min(1, room / picture.Size.Width);
        if (picture.Size.Width * fit < 24)
        {
            return;
        }

        var size = picture.Size * fit;
        var middle = new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        var frame = new Rect(middle.X - (size.Width / 2) - 3, middle.Y - (size.Height / 2) - 3, size.Width + 6, size.Height + 6);
        context.DrawRectangle(Brush("Hammock.Surface"), new Pen(Brush("Hammock.Line"), 1), frame, 3, 3);
        var inner = frame.Deflate(3);
        using (context.PushClip(inner))
        {
            const double Square = 6;
            context.FillRectangle(Brush("Hammock.Checker.Light"), inner);
            var dark = Brush("Hammock.Checker.Dark");
            for (var y = 0; y * Square < inner.Height; y++)
            {
                for (var x = (y % 2); x * Square < inner.Width; x += 2)
                {
                    context.FillRectangle(dark, new Rect(inner.X + (x * Square), inner.Y + (y * Square), Square, Square));
                }
            }
        }

        context.DrawImage(picture, inner);
    }

    private void DrawWireText(DrawingContext context, Point from, Point to, string text)
    {
        if (_zoom < 0.5)
        {
            return;
        }

        var shown = Text(text, Brush("Hammock.TextSoft"), small: true);
        var middle = new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        var pill = new Rect(middle.X - (shown.Width / 2) - 5, middle.Y - (shown.Height / 2) - 2, shown.Width + 10, shown.Height + 4);
        context.DrawRectangle(Brush("Hammock.Surface"), new Pen(Brush("Hammock.Line"), 1), pill, 3, 3);
        context.DrawText(shown, new Point(pill.X + 5, pill.Y + 2));
    }

    private void DrawNode(DrawingContext context, LookGraph graph, NodeBox box, bool selected, bool problem)
    {
        var node = box.Node;
        using var faded = context.PushOpacity(node.Muted ? 0.45 : 1);
        var border = selected ? Brush("Hammock.Accent") : problem ? Brush("Hammock.Problem") : Brush("Hammock.Line");
        context.DrawRectangle(Brush("Hammock.Raised"), new Pen(border, selected ? 2 : 1), box.Bounds, 4, 4);

        // The header in the colour of what the node is for, so a graph reads at a glance, even zoomed far out.
        var header = box.Header;
        var family = FamilyBrush(node.Kind);
        context.DrawRectangle(Brush("Hammock.Surface"), null, header.Deflate(1), 3, 3);
        using (context.PushOpacity(_zoom >= 0.35 ? 0.3 : 0.6))
        {
            context.DrawRectangle(family, null, header.Deflate(1), 3, 3);
        }

        context.FillRectangle(family, new Rect(header.X + 1, header.Y + 1, 4, header.Height - 2));
        if (_zoom >= 0.35)
        {
            var time = Editor?.NodeTimes.TryGetValue(node.Id, out var took) == true ? took : (TimeSpan?)null;
            var room = header.Width - 22 - (MarkSize * (problem ? 3 : time is not null ? 2 : 1));
            var title = NodeText.Title(node) + (node.Inner is not null ? "  ▸" : "");
            var shown = Text(title, Brush("Hammock.Text"), small: false, bold: true, maxWidth: room);
            context.DrawText(shown, new Point(header.X + 11, header.Y + ((header.Height - shown.Height) / 2)));

            var help = _hovered == (node.Id, HeaderMark.Help);
            DrawMark("?", Brush(help ? "Hammock.Text" : "Hammock.TextSoft"), HeaderMark.Help, help ? 1 : 0.7);
            if (problem)
            {
                DrawMark("!", Brush("Hammock.Problem"), HeaderMark.Problem, 1);
            }

            if (time is { } t)
            {
                var light = MarkAt(box, HeaderMark.Light);
                var colour = Brush("Hammock.Speed." + LookCosts.SpeedOf(t));
                using (context.PushOpacity(0.3))
                {
                    context.DrawEllipse(colour, null, light.Center, 5.5, 5.5);
                }

                context.DrawEllipse(colour, null, light.Center, 3.5, 3.5);
            }
        }

        void DrawMark(string mark, IBrush brush, HeaderMark which, double opacity)
        {
            var at = MarkAt(box, which);
            var shown = Text(mark, brush, small: false, bold: true);
            using var softer = context.PushOpacity(opacity);
            context.DrawText(shown, new Point(at.Center.X - (shown.Width / 2), at.Center.Y - (shown.Height / 2)));
        }

        foreach (var row in box.Rows)
        {
            DrawRow(context, graph, node, row);
        }
    }

    private static Rect MarkAt(NodeBox box, HeaderMark mark)
    {
        var place = mark switch { HeaderMark.Help => 1, HeaderMark.Light => 2, _ => 3 };
        return new Rect(box.Header.Right - 4 - (place * MarkSize), box.Header.Y + ((box.Header.Height - MarkSize) / 2), MarkSize, MarkSize);
    }

    // The mark on a node's header under a panel point.
    private (NodeId Node, HeaderMark Mark)? MarkUnder(Point panel)
    {
        if (_zoom < 0.35 || Editor is not { } editor || editor.NodeAt(panel) is not { } box)
        {
            return null;
        }

        return MarkAt(box, HeaderMark.Help).Inflate(1).Contains(panel) ? (box.Node.Id, HeaderMark.Help)
            : editor.NodeTimes.ContainsKey(box.Node.Id) && MarkAt(box, HeaderMark.Light).Contains(panel) ? (box.Node.Id, HeaderMark.Light)
            : null;
    }

    // Words beside the pointer, kept inside the control: drawn here as they follow a mark, not the whole control.
    private void DrawTip(DrawingContext context, string text, Point at, Rect bounds)
    {
        var shown = Text(text, Brush("Hammock.Text"), small: true);
        var box = new Rect(Math.Clamp(at.X, 4, Math.Max(4, bounds.Width - shown.Width - 20)), Math.Min(at.Y + 6, bounds.Height - shown.Height - 14), shown.Width + 16, shown.Height + 10);
        context.DrawRectangle(Brush("Hammock.Surface"), new Pen(Brush("Hammock.Line"), 1), box, 3, 3);
        context.DrawText(shown, new Point(box.X + 8, box.Y + 5));
    }

    // A small chip of a colour, right-aligned in a row; returns how much room it took.
    private double DrawChip(DrawingContext context, Colour colour, double right, double middle)
    {
        if (Editor?.Current is not { } project)
        {
            return 0;
        }

        const double Size = 10;
        context.DrawRectangle(ColourBrushes.For(colour, project), new Pen(Brush("Hammock.Line"), 1), new Rect(right - Size, middle - (Size / 2), Size, Size), 2, 2);
        return Size + 5;
    }

    // The mark of a value that is the shared light's, right-aligned in a row; returns how much room it took.
    private double DrawSun(DrawingContext context, double right, double middle)
    {
        if (!this.TryFindResource("Icon.ProjectLight", out var found) || found is not Geometry sun)
        {
            return 0;
        }

        const double Size = 11;
        using (context.PushTransform(Matrix.CreateScale(Size / 24, Size / 24) * Matrix.CreateTranslation(right - Size, middle - (Size / 2))))
        {
            context.DrawGeometry(null, new Pen(Brush("Hammock.TextSoft"), 2.25) { LineCap = PenLineCap.Round }, sun);
        }

        return Size + 4;
    }

    private void DrawRow(DrawingContext context, LookGraph graph, LookNode node, NodeRow row)
    {
        var middle = row.Bounds.Y + (row.Bounds.Height / 2);
        if (_zoom >= 0.35)
        {
            switch (row.Kind)
            {
                case NodeRowKind.Output:
                {
                    var label = Text(NodeText.Port(row.Name), Brush("Hammock.TextSoft"), small: true);
                    context.DrawText(label, new Point(row.Bounds.Right - 12 - label.Width, middle - (label.Height / 2)));

                    // The layer's own properties, as they are now.
                    if (node.Kind == NodeCatalogue.LayerIn && Editor is { } editor && editor.LayerText.TryGetValue(row.Name, out var now))
                    {
                        var left = row.Bounds.X + 12;
                        if (editor.LayerColours.TryGetValue(row.Name, out var colour))
                        {
                            left += DrawChip(context, colour, left + 10, middle);
                        }

                        var shown = Text(now, Brush("Hammock.TextDim"), small: true, maxWidth: row.Bounds.Right - 20 - label.Width - left);
                        context.DrawText(shown, new Point(left, middle - (shown.Height / 2)));
                    }

                    break;
                }

                case NodeRowKind.Input:
                {
                    var label = Text(NodeText.Port(row.Name), Brush("Hammock.TextSoft"), small: true);
                    context.DrawText(label, new Point(row.Bounds.X + 12, middle - (label.Height / 2)));
                    if (row.Type == PortType.Colours && graph.LinkInto(node.Id, row.Name) is null && Value(node, row) is ColoursSetting { Row.IsEmpty: false } colours && Editor is { } of)
                    {
                        DrawRow(context, Services.Design.ColourRow.Only(colours.Row), row.Bounds.Right - 10, middle, NodeCatalogue.UsesColoursOneByOne(node));
                    }
                    else if (graph.LinkInto(node.Id, row.Name) is null && OwnValue(graph, node, row) is { } value)
                    {
                        var right = row.Bounds.Right - 10;
                        if (SharedLight.Follows(graph, node, row.Name))
                        {
                            right -= DrawSun(context, right, middle);
                        }
                        else if (Value(node, row) is ColourSetting own)
                        {
                            right -= DrawChip(context, own.Colour, right, middle);
                        }

                        var shown = Text(value, Brush("Hammock.TextDim"), small: true, maxWidth: right - row.Bounds.X - label.Width - 20);
                        context.DrawText(shown, new Point(right - shown.Width, middle - (shown.Height / 2)));
                    }

                    break;
                }

                default:
                {
                    var label = Text(NodeText.Port(row.Name), Brush("Hammock.TextDim"), small: true);
                    context.DrawText(label, new Point(row.Bounds.X + 12, middle - (label.Height / 2)));
                    if (node.SettingOf(row.Name) is ColoursSetting { Row.IsEmpty: false } && Editor is { } its)
                    {
                        DrawRow(context, its.RowOf(graph, node, row.Name), row.Bounds.Right - 10, middle);
                        break;
                    }

                    var value = Text(OptionValue(node, row.Name), Brush("Hammock.TextSoft"), small: true, maxWidth: row.Bounds.Width - label.Width - 30);
                    context.DrawText(value, new Point(row.Bounds.Right - 10 - value.Width, middle - (value.Height / 2)));
                    break;
                }
            }
        }

        if (row.Kind != NodeRowKind.Option)
        {
            var fill = PortBrush(row.Type);
            var line = new Pen(row.Type is null ? fill : Brush("Hammock.Surface"), 1.5);
            if (row.Type == PortType.Points)
            {
                context.DrawGeometry(fill, line, Diamond(row.Port, PortRadius + 1.5));
            }
            else if (row.Type == PortType.Colours)
            {
                // Square: a row of colours isn't one colour, however alike their wires look.
                context.DrawRectangle(fill, line, new Rect(row.Port.X - PortRadius + 0.5, row.Port.Y - PortRadius + 0.5, (2 * PortRadius) - 1, (2 * PortRadius) - 1), 1, 1);
            }
            else
            {
                context.DrawEllipse(row.Type is null ? null : fill, line, row.Port, PortRadius, PortRadius);
            }
        }
    }

    // A gradient's colours as a strip.
    private void DrawRow(DrawingContext context, Services.Design.ColourRow row, double right, double middle, bool isBanded = false)
    {
        var project = Editor!.Current;
        var brush = GradientBar.Fill(
            [.. row.All.Select(c => new BarColour(c.Place, ColourBrushes.ToColor(c.Colour, project)))],
            isBanded ? [.. row.Bands().Select(b => (b.From, b.To, ColourBrushes.ToColor(b.Colour, project)))] : []);
        context.DrawRectangle(brush, new Pen(Brush("Hammock.Line"), 1), new Rect(right - 64, middle - 5, 64, 10), 2, 2);
    }

    private static LookValue? Value(LookNode node, NodeRow row) => node.SettingOf(row.Name) ?? NodeCatalogue.Find(node.Kind)?.Input(row.Name)?.Default;

    // The value the node uses when nothing is wired in: the shared light's where it follows that, not its own.
    private string? OwnValue(LookGraph graph, LookNode node, NodeRow row)
    {
        var project = Editor?.Current;
        var value = project is not null && SharedLight.ValueOf(project.Light, graph, node, row.Name) is { } shared ? new NumberSetting(shared) : Value(node, row);
        return value switch
        {
            NumberSetting n => n.Number.ToString("0.###", Wording.Culture),
            LengthSetting l => Model.Units.LengthText.Format(l.Length, Model.Units.LengthUnit.Millimetre, Wording.Culture),
            ColourSetting c when project is not null => Services.Design.ColourText.Format(c.Colour, project, Wording.Culture),
            YesNoSetting b => b.Value ? Hammock.App.Resources.Strings.Nodes_Yes : Hammock.App.Resources.Strings.Nodes_No,
            TextSetting t => $"“{t.Text}”",
            _ => null,
        };
    }

    private string OptionValue(LookNode node, string name)
    {
        var option = NodeCatalogue.Find(node.Kind)?.Options.FirstOrDefault(o => o.Name == name);
        return node.SettingOf(name) switch
        {
            ChoiceSetting c => NodeText.Choice(c.Choice),
            FieldSetting f => Editor?.Current.Schema.Find(f.Field)?.Name ?? "—",
            AssetSetting a => a.Asset,
            _ => option?.Default is { } d ? NodeText.Choice(d) : "—",
        };
    }

    private FormattedText Text(string text, IBrush brush, bool small, bool bold = false, double maxWidth = double.PositiveInfinity)
    {
        var font = this.TryFindResource("Hammock.BodyFont", out var f) && f is FontFamily family ? family : FontFamily.Default;
        var shown = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(font, FontStyle.Normal, bold ? FontWeight.SemiBold : FontWeight.Normal), small ? 10.5 : 11.5, brush)
        {
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (double.IsFinite(maxWidth))
        {
            shown.MaxTextWidth = Math.Max(10, maxWidth);
        }

        return shown;
    }

    private IBrush Brush(string key) => this.TryFindResource(key, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    private static StreamGeometry Diamond(Point middle, double radius)
    {
        var diamond = new StreamGeometry();
        using var g = diamond.Open();
        g.BeginFigure(new Point(middle.X, middle.Y - radius), true);
        g.LineTo(new Point(middle.X + radius, middle.Y));
        g.LineTo(new Point(middle.X, middle.Y + radius));
        g.LineTo(new Point(middle.X - radius, middle.Y));
        g.EndFigure(true);
        return diamond;
    }

    private IBrush PortBrush(PortType? type) => type is { } t ? Brush("Hammock.Port." + t) : Brush("Hammock.TextDim");

    private IBrush FamilyBrush(string kind) =>
        kind is LookGraph.GroupKind or LookGraph.GroupInputKind or LookGraph.GroupOutputKind || NodeCatalogue.Find(kind) is not null
            ? Brush(NodeText.FamilyColour(kind))
            : Brush("Hammock.Problem");

    // --- Finding what is under the pointer ---

    private (NodeBox Box, NodeRow Row)? PortAt(Point panel)
    {
        var reach = (PortRadius + 4) / Math.Min(1, _zoom);
        foreach (var box in (Editor?.Boxes ?? []).Reverse())
        {
            foreach (var row in box.Rows.Where(r => r.Kind != NodeRowKind.Option))
            {
                if (Math.Abs(row.Port.X - panel.X) <= reach && Math.Abs(row.Port.Y - panel.Y) <= reach)
                {
                    return (box, row);
                }
            }
        }

        return null;
    }

    // The port a wire being drawn would join, if the pointer is near one that fits.
    private Point? Snapped(Point panel)
    {
        if (_wire is not { } wire || Editor is not { } editor || PortAt(panel) is not { } hit)
        {
            return null;
        }

        return Fits(editor, wire, hit.Box.Node.Id, hit.Row) ? hit.Row.Port : null;
    }

    private static bool Fits(NodeEditorViewModel editor, (NodeId Node, string Port, bool FromOutput, PortType? Type) wire, NodeId node, NodeRow row) =>
        wire.FromOutput
            ? row.Kind == NodeRowKind.Input && editor.Fits(wire.Node, wire.Port, node, row.Name)
            : row.Kind == NodeRowKind.Output && editor.Fits(node, row.Name, wire.Node, wire.Port);

    // --- Pointer ---

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (Editor is not { } editor)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        _pressed = _pointer = point.Position;
        _panAtPress = _pan;
        _moved = false;
        var panel = ToPanel(point.Position);
        var modifiers = e.KeyModifiers;

        if (point.Properties.IsMiddleButtonPressed || (point.Properties.IsLeftButtonPressed && (_spaceHeld || modifiers.HasFlag(KeyModifiers.Alt))))
        {
            _drag = Drag.Pan;
        }
        else if (point.Properties.IsRightButtonPressed)
        {
            if (editor.Graph is not null)
            {
                AddNodeRequested?.Invoke(this, new AddNodeRequestedEventArgs(point.Position, panel));
            }

            e.Handled = true;
            return;
        }
        else if (!point.Properties.IsLeftButtonPressed || editor.Graph is not { } graph)
        {
            return;
        }
        else if (MarkUnder(panel) is { Mark: HeaderMark.Help } mark && editor.Boxes.FirstOrDefault(b => b.Node.Id == mark.Node) is { } asked)
        {
            var at = MarkAt(asked, HeaderMark.Help);
            HelpRequested?.Invoke(this, new NodeHelpRequestedEventArgs(mark.Node, new Rect(ToScreen(at.TopLeft), ToScreen(at.BottomRight))));
            e.Handled = true;
            return;
        }
        else if (PortAt(panel) is { } port)
        {
            StartWire(editor, graph, port.Box, port.Row);
        }
        else if (editor.NodeAt(panel) is { } box)
        {
            if (e.ClickCount == 2 && box.Node.Inner is not null)
            {
                editor.Open(box.Node.Id);
                _drag = Drag.None;
                e.Handled = true;
                return;
            }

            var ctrl = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);
            if (ctrl)
            {
                editor.Select([box.Node.Id], toggle: true);
            }
            else if (modifiers.HasFlag(KeyModifiers.Shift))
            {
                editor.Select([box.Node.Id], extend: true);
            }
            else if (!editor.Selected.Contains(box.Node.Id))
            {
                editor.Select([box.Node.Id]);
            }

            _drag = editor.Selected.Contains(box.Node.Id) ? Drag.Move : Drag.None;
        }
        else
        {
            if (!modifiers.HasFlag(KeyModifiers.Shift))
            {
                editor.Select([]);
            }

            _drag = Drag.Box;
        }

        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    private void StartWire(NodeEditorViewModel editor, LookGraph graph, NodeBox box, NodeRow row)
    {
        // An input with a wire picks the wire up from its source, as in Blender: drop it elsewhere or let go to take it away.
        if (row.Kind == NodeRowKind.Input && graph.LinkInto(box.Node.Id, row.Name) is { } link)
        {
            var source = editor.Boxes.FirstOrDefault(b => b.Node.Id == link.From);
            editor.Disconnect(box.Node.Id, row.Name);
            _wire = (link.From, link.Output, true, source?.Output(link.Output)?.Type ?? row.Type);
        }
        else
        {
            _wire = (box.Node.Id, row.Name, row.Kind == NodeRowKind.Output, row.Type);
        }

        _drag = Drag.Wire;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        var travelled = _pointer - _pressed;
        if (!_moved && Math.Abs(travelled.X) + Math.Abs(travelled.Y) >= DragStart)
        {
            _moved = true;
            if (_drag == Drag.Move)
            {
                Editor?.BeginMove();
            }
        }

        switch (_drag)
        {
            case Drag.Pan:
                _pan = _panAtPress + travelled;
                break;
            case Drag.Move when _moved:
                Editor?.ShowMove(travelled.X / _zoom, travelled.Y / _zoom);
                break;
            case Drag.Box or Drag.Wire:
                break;
            default:
                Hover(MarkUnder(ToPanel(_pointer)));
                return;
        }

        InvalidateVisual();
    }

    private void Hover((NodeId Node, HeaderMark Mark)? mark)
    {
        if (mark != _hovered)
        {
            _hovered = mark;
            Cursor = mark?.Mark == HeaderMark.Help ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(null);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var editor = Editor;
        var panel = ToPanel(e.GetPosition(this));
        AddNodeRequestedEventArgs? add = null;
        switch (_drag)
        {
            case Drag.Move when _moved:
                editor?.FinishMove();
                break;
            case Drag.Box when editor is not null:
            {
                var area = new Rect(ToPanel(_pressed), panel).Normalize();
                if (_moved)
                {
                    editor.Select(editor.Boxes.Where(b => area.Intersects(b.Bounds)).Select(b => b.Node.Id), extend: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                }

                break;
            }

            case Drag.Wire when editor is not null && _wire is { } wire:
                if (PortAt(panel) is { } hit && Fits(editor, wire, hit.Box.Node.Id, hit.Row))
                {
                    if (wire.FromOutput)
                    {
                        editor.Connect(wire.Node, wire.Port, hit.Box.Node.Id, hit.Row.Name);
                    }
                    else
                    {
                        editor.Connect(hit.Box.Node.Id, hit.Row.Name, wire.Node, wire.Port);
                    }
                }
                else if (_moved && wire.Type is { } type && editor.NodeAt(panel) is null && Bounds.WithX(0).WithY(0).Contains(e.GetPosition(this)))
                {
                    // Let go over empty space: offer what can go on the wire.
                    add = new AddNodeRequestedEventArgs(e.GetPosition(this), panel) { Wire = new WireStart(wire.Node, wire.Port, wire.FromOutput, type) };
                }

                break;
        }

        _drag = Drag.None;
        _wire = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
        if (add is not null)
        {
            AddNodeRequested?.Invoke(this, add);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag == Drag.Move)
        {
            Editor?.CancelMove();
        }

        _drag = Drag.None;
        _wire = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var at = e.GetPosition(this);
        var before = ToPanel(at);
        _zoom = Math.Clamp(_zoom * Math.Pow(1.15, e.Delta.Y), MinZoom, MaxZoom);
        _pan = new Vector(at.X - (before.X * _zoom), at.Y - (before.Y * _zoom));
        e.Handled = true;
        InvalidateVisual();
    }

    // --- Keys ---

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor is not { } editor)
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Space:
                _spaceHeld = true;
                Cursor = new Cursor(StandardCursorType.Hand);
                break;
            case Key.A when shift && !ctrl && editor.Graph is not null:
            {
                var at = Bounds.Contains(_pointer) ? _pointer : new Point(Bounds.Width / 2, Bounds.Height / 2);
                AddNodeRequested?.Invoke(this, new AddNodeRequestedEventArgs(at, ToPanel(at)));
                break;
            }

            case Key.A when ctrl: editor.SelectAll(); break;
            case Key.D when shift && !ctrl: editor.DuplicateSelectedCommand.Execute(null); break;
            case Key.C when ctrl: editor.CopySelectedCommand.Execute(null); break;
            case Key.X when ctrl: editor.CutSelectedCommand.Execute(null); break;
            case Key.V when ctrl: editor.Paste(ToPanel(Bounds.Contains(_pointer) ? _pointer : new Point(Bounds.Width / 2, Bounds.Height / 2))); break;
            case Key.G when ctrl && shift: editor.UngroupSelectedCommand.Execute(null); break;
            case Key.G when ctrl: editor.GroupSelectedCommand.Execute(null); break;
            case Key.Tab when editor.Selected.Count == 1 && editor.Graph?.Find(editor.Selected.First())?.Inner is not null: editor.OpenGroupCommand.Execute(null); break;
            case Key.Tab: editor.CloseGroupCommand.Execute(null); break;
            case Key.M when !ctrl: editor.MuteSelectedCommand.Execute(null); break;
            case Key.Delete or Key.Back or Key.X when !ctrl: editor.DeleteSelectedCommand.Execute(null); break;
            case Key.Home: FrameAll(); break;
            case Key.Escape when _drag == Drag.Move:
                editor.CancelMove();
                _drag = Drag.None;
                break;
            case Key.Escape: editor.Select([]); break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _spaceHeld = false;
            Cursor = Cursor.Default;
            e.Handled = true;
        }
    }
}
