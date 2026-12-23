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

        context.DrawGeometry(null, new Pen(PortBrush(type), lit ? 3 : 2) { LineCap = PenLineCap.Round }, geometry);
    }

    // The picture flowing along a wire, on a checkerboard so what is see-through reads as such.
    private void DrawWirePicture(DrawingContext context, Point from, Point to, Avalonia.Media.Imaging.Bitmap picture)
    {
        if (_zoom < 0.5)
        {
            return;
        }

        // Fitted into the gap between the ports, so it never covers a node; none when there's no room for one.
        var room = Math.Min(Math.Abs(to.X - from.X) - 24, 96);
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

        // The header: its family's colour along the top, the title, and a mark for groups and problems.
        var header = box.Header;
        context.DrawRectangle(Brush("Hammock.Surface"), null, header.Deflate(1), 3, 3);
        context.FillRectangle(FamilyBrush(node.Kind), new Rect(header.X + 1, header.Y + 1, header.Width - 2, 3));
        var title = NodeText.Title(node) + (node.Inner is not null ? "  ▸" : "");
        if (_zoom >= 0.35)
        {
            var shown = Text(title, Brush("Hammock.Text"), small: false, bold: true, maxWidth: header.Width - 28);
            context.DrawText(shown, new Point(header.X + 8, header.Y + ((header.Height - shown.Height) / 2) + 1));
            if (problem)
            {
                var mark = Text("!", Brush("Hammock.Problem"), small: false, bold: true);
                context.DrawText(mark, new Point(header.Right - 14, header.Y + ((header.Height - mark.Height) / 2) + 1));
            }
        }

        foreach (var row in box.Rows)
        {
            DrawRow(context, graph, node, row);
        }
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
                    break;
                }

                case NodeRowKind.Input:
                {
                    var label = Text(NodeText.Port(row.Name), Brush("Hammock.TextSoft"), small: true);
                    context.DrawText(label, new Point(row.Bounds.X + 12, middle - (label.Height / 2)));
                    if (graph.LinkInto(node.Id, row.Name) is null && OwnValue(node, row) is { } value)
                    {
                        var shown = Text(value, Brush("Hammock.TextDim"), small: true, maxWidth: row.Bounds.Width - label.Width - 30);
                        context.DrawText(shown, new Point(row.Bounds.Right - 10 - shown.Width, middle - (shown.Height / 2)));
                    }

                    break;
                }

                default:
                {
                    var label = Text(NodeText.Port(row.Name), Brush("Hammock.TextDim"), small: true);
                    context.DrawText(label, new Point(row.Bounds.X + 12, middle - (label.Height / 2)));
                    var value = Text(OptionValue(node, row.Name), Brush("Hammock.TextSoft"), small: true, maxWidth: row.Bounds.Width - label.Width - 30);
                    context.DrawText(value, new Point(row.Bounds.Right - 10 - value.Width, middle - (value.Height / 2)));
                    break;
                }
            }
        }

        if (row.Kind != NodeRowKind.Option)
        {
            var fill = PortBrush(row.Type);
            context.DrawEllipse(row.Type is null ? null : fill, new Pen(row.Type is null ? fill : Brush("Hammock.Surface"), 1.5), row.Port, PortRadius, PortRadius);
        }
    }

    private string? OwnValue(LookNode node, NodeRow row)
    {
        var value = node.SettingOf(row.Name) ?? NodeCatalogue.Find(node.Kind)?.Input(row.Name)?.Default;
        var project = Editor?.Current;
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

    private IBrush PortBrush(PortType? type) => type is { } t ? Brush("Hammock.Port." + t) : Brush("Hammock.TextDim");

    private IBrush FamilyBrush(string kind) => kind switch
    {
        LookGraph.GroupKind or LookGraph.GroupInputKind or LookGraph.GroupOutputKind => Brush("Hammock.Accent"),
        _ when NodeCatalogue.Find(kind) is null => Brush("Hammock.Problem"),
        _ => NodeText.FamilyKey(kind) switch
        {
            "picture" => Brush("Hammock.Port.Picture"),
            "colour" => Brush("Hammock.Port.Colour"),
            "shape" => Brush("Hammock.Port.Shape"),
            "logic" => Brush("Hammock.Port.YesNo"),
            "value" => Brush("Hammock.Port.Number"),
            "card" => Brush("Hammock.Port.Text"),
            "layer" or "look" => Brush("Hammock.TextSoft"),
            _ => Brush("Hammock.Problem"),
        },
    };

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
                return;
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var editor = Editor;
        var panel = ToPanel(e.GetPosition(this));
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

                break;
        }

        _drag = Drag.None;
        _wire = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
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
