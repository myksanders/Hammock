using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

public sealed class DesignSessionTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;
    private readonly RectangleLayer _a = RectangleLayer.Create("A", Length.Point(10), Length.Point(10), Length.Point(20), Length.Point(20));
    private readonly RectangleLayer _b = RectangleLayer.Create("B", Length.Point(100), Length.Point(100), Length.Point(20), Length.Point(20));

    public DesignSessionTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _c.AddLayer(id, _a);
        _c.AddLayer(id, _b);
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    private RectD Box(LayerId id) => LayerGeometry.CardBounds(T, id);

    private void DragFrom(PointD from, PointD to, DragKeys keys = DragKeys.None)
    {
        _d.Press(from, keys, Reach);
        _d.DragTo(new PointD((from.X + to.X) / 2, (from.Y + to.Y) / 2), keys, Reach);
        _d.DragTo(to, keys, Reach);
        _d.Release();
    }

    [Fact]
    public void Clicking_selects_a_layer_and_shift_clicking_adds_or_removes_one()
    {
        _d.Press(new PointD(15, 15), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([_a.Id], _d.Selection);

        _d.Press(new PointD(105, 105), DragKeys.Shift, Reach);
        Assert.Equal([_a.Id, _b.Id], _d.Selection);
        _d.Press(new PointD(15, 15), DragKeys.Shift, Reach);
        Assert.Equal([_b.Id], _d.Selection);

        _d.Press(new PointD(300, 5), DragKeys.None, Reach);
        _d.Release();
        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void A_layer_off_the_card_on_the_pasteboard_can_be_selected_and_dragged_back()
    {
        // The card is 63 mm (about 179 pt) wide: this lies wholly to its right.
        DragFrom(new PointD(105, 105), new PointD(305, 105));
        _d.Press(new PointD(700, 5), DragKeys.None, Reach);
        _d.Release();
        Assert.Empty(_d.Selection);

        _d.Press(new PointD(305, 105), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([_b.Id], _d.Selection);

        DragFrom(new PointD(305, 105), new PointD(105, 105));
        Assert.Equal(100, Box(_b.Id).X, 3);
    }

    [Fact]
    public void Dragging_a_layer_moves_it_as_one_undo_step()
    {
        var undo = _s.Document.UndoCount;

        DragFrom(new PointD(15, 15), new PointD(45.3, 25.7));

        Assert.Equal(new RectD(40.3, 20.7, 20, 20), Round(Box(_a.Id)));
        Assert.Equal(undo + 1, _s.Document.UndoCount);
        Assert.Equal(EditLabels.MoveLayers, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_moving_layer_snaps_to_nearby_lines_and_shift_keeps_it_straight()
    {
        // A's left edge lands 1 point from the trim edge: it snaps onto it.
        DragFrom(new PointD(15, 15), new PointD(6, 30));
        Assert.Equal(0, Box(_a.Id).X, 3);
        Assert.Null(_d.Guides);

        DragFrom(new PointD(105, 105), new PointD(140, 112), DragKeys.Shift);
        Assert.Equal(100, Box(_b.Id).Y, 3);
    }

    [Fact]
    public void A_marquee_selects_the_layers_it_touches()
    {
        _d.Press(new PointD(5, 5), DragKeys.None, Reach);
        _d.DragTo(new PointD(150, 150), DragKeys.None, Reach);

        Assert.Equal(new RectD(5, 5, 145, 145), _d.Marquee);
        Assert.Equal([_a.Id, _b.Id], _d.Selection);
        _d.Release();
        Assert.Null(_d.Marquee);
    }

    [Fact]
    public void A_locked_layer_cannot_be_picked_on_the_canvas()
    {
        _c.SetLocked(_d.TemplateId, _a.Id, true);

        _d.Press(new PointD(15, 15), DragKeys.None, Reach);

        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void Drawing_a_rectangle_adds_a_white_cmyk_shape_selects_it_and_returns_to_the_selection_tool()
    {
        _d.Tool = DesignTool.Rectangle;

        DragFrom(new PointD(50, 50), new PointD(80, 60));

        var layer = Assert.IsType<RectangleLayer>(T.Layers[^1]);
        Assert.Equal(("Rectangle", 30.0, 10.0), (layer.Name, Math.Round(layer.Width.Points, 3), Math.Round(layer.Height.Points, 3)));
        Assert.Equal(new SolidPaint(new CmykColour(0, 0, 0, 0)), layer.Fill);
        Assert.Equal([layer.Id], _d.Selection);
        Assert.Equal(DesignTool.Select, _d.Tool);
        Assert.Equal(EditLabels.AddLayer, _s.Document.UndoLabel);
    }

    [Fact]
    public void Shift_draws_a_circle_alt_draws_from_the_centre_and_a_click_makes_a_standard_size()
    {
        _d.Tool = DesignTool.Ellipse;
        DragFrom(new PointD(50, 50), new PointD(80, 60), DragKeys.Shift | DragKeys.Alt);
        Assert.Equal(new RectD(20, 20, 60, 60), Round(Box(T.Layers[^1].Id)));

        _d.Tool = DesignTool.ArtFrame;
        _d.Press(new PointD(10, 200), DragKeys.None, Reach);
        _d.Release();
        var frame = Assert.IsType<ArtFrameLayer>(T.Layers[^1]);
        Assert.Equal(Length.Millimetre(20).Points, frame.Width.Points, 3);
    }

    [Fact]
    public void The_text_tool_drags_out_a_text_frame_that_says_what_it_is()
    {
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 40), new PointD(120, 70));

        var text = Assert.IsType<TextLayer>(T.Layers[^1]);
        Assert.Equal("Text", text.Name);
        var paragraph = Assert.Single(text.Paragraphs);
        Assert.Equal([new LiteralText("Text")], paragraph.Content);
        Assert.Equal(NewShapes.Text, paragraph.Style);
        Assert.Equal(new CmykColour(0, 0, 0, 100), paragraph.Style.Colour);
        Assert.Equal(TextFit.Default, text.Fit);
        Assert.Equal(new RectD(20, 40, 100, 30), Round(Box(text.Id)));
        Assert.Equal([text.Id], _d.Selection);
    }

    [Fact]
    public void The_text_style_changes_for_every_selected_text_frame_and_nothing_else()
    {
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 40), new PointD(120, 70));
        var first = _d.Selection[0];
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 140), new PointD(120, 170));
        _d.Select([first, _d.Selection[0], _a.Id]);

        _d.SetTextStyle(EditLabels.FontSize, s => s with { Size = Length.Point(14) });

        Assert.Equal(2, _d.SelectedText.Count);
        Assert.All(_d.SelectedText, t => Assert.Equal(Length.Point(14), t.Paragraphs[0].Style.Size));
        Assert.Equal(EditLabels.FontSize, _s.Document.UndoLabel);
        Assert.Equal(_a, T.FindLayer(_a.Id));
    }

    [Fact]
    public void Text_frames_in_a_selected_group_take_the_change_too()
    {
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 40), new PointD(120, 70));
        _d.Select([_d.Selection[0], _a.Id]);
        _d.Group();

        _d.SetTextContent([new LiteralText("Grouped")]);

        Assert.Equal([new LiteralText("Grouped")], Assert.Single(_d.SelectedText).Paragraphs[0].Content);
        Assert.Equal(EditLabels.EditText, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_style_the_template_cannot_take_is_refused()
    {
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 40), new PointD(120, 70));

        Assert.Throws<Hammock.Model.Editing.InvalidEditException>(() => _d.SetTextStyle(EditLabels.Font, s => s with { Weight = 5000 }));
        Assert.Equal(TextStyle.Regular, Assert.Single(_d.SelectedText).Paragraphs[0].Style.Weight);
    }

    private TextLayer NewText()
    {
        _d.Tool = DesignTool.Text;
        DragFrom(new PointD(20, 40), new PointD(120, 70));
        return Assert.Single(_d.SelectedText);
    }

    private TextLayer Text => Assert.Single(_d.SelectedText);

    [Fact]
    public void A_paragraph_is_added_after_the_chosen_one_in_its_look_and_can_be_moved_and_removed()
    {
        NewText();
        _d.SetTextStyle(EditLabels.FontSize, s => s with { Size = Length.Point(14) });

        _d.AddParagraph(0, [new LiteralText("Second")]);
        _d.AddParagraph(0, [new LiteralText("Middle")]);

        Assert.Equal(["Text", "Middle", "Second"], Text.Paragraphs.Select(p => ((LiteralText)p.Content[0]).Text));
        Assert.All(Text.Paragraphs, p => Assert.Equal(Length.Point(14), p.Style.Size));
        Assert.Equal(EditLabels.AddParagraph, _s.Document.UndoLabel);

        _d.MoveParagraph(2, 0);
        Assert.Equal(["Second", "Text", "Middle"], Text.Paragraphs.Select(p => ((LiteralText)p.Content[0]).Text));

        _d.RemoveParagraph(1);
        _d.RemoveParagraph(1);
        _d.RemoveParagraph(0);
        Assert.Equal("Second", ((LiteralText)Assert.Single(Text.Paragraphs).Content[0]).Text);
    }

    [Fact]
    public void Words_and_looks_change_only_the_chosen_paragraph()
    {
        NewText();
        _d.AddParagraph(0, [new LiteralText("Second")]);

        _d.SetTextContent([new LiteralText("Changed")], 1);
        _d.SetTextStyle(EditLabels.Leading, s => s with { Leading = 1.5 }, 1);

        Assert.Equal([new LiteralText("Text")], Text.Paragraphs[0].Content);
        Assert.Equal([new LiteralText("Changed")], Text.Paragraphs[1].Content);
        Assert.Equal(NewShapes.Text.Leading, Text.Paragraphs[0].Style.Leading);
        Assert.Equal(1.5, Text.Paragraphs[1].Style.Leading);
    }

    [Fact]
    public void How_a_frame_fits_its_paragraphs_is_one_setting_for_the_frame()
    {
        NewText();

        _d.SetTextFit(EditLabels.ShrinkToFit, f => f with { ShrinkTo = 0.5, VerticalAlignment = VerticalAlignment.Bottom });

        Assert.Equal(new TextFit(VerticalAlignment.Bottom, 0.5), Text.Fit);
        Assert.Equal(EditLabels.ShrinkToFit, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_paragraph_linked_to_a_style_takes_its_look_and_styling_it_by_hand_unlinks_it()
    {
        NewText();
        var style = ParagraphStyle.Create("Rules", NewShapes.Text with { Size = Length.Point(7), SpaceAfter = Length.Point(2) });
        _s.Document.Edit("Add style", t => t.AddParagraphStyle(style));

        _d.LinkParagraphStyle(0, style);
        Assert.Equal(style.Id, Text.Paragraphs[0].Linked);
        Assert.Equal(style.Style, Text.Paragraphs[0].Style);

        _d.SetTextStyle(EditLabels.Leading, s => s with { Leading = 2 }, 0);
        Assert.Null(Text.Paragraphs[0].Linked);
        Assert.Equal(Length.Point(7), Text.Paragraphs[0].Style.Size);

        _d.LinkParagraphStyle(0, style);
        _d.LinkParagraphStyle(0, null);
        Assert.Null(Text.Paragraphs[0].Linked);
        Assert.Equal(style.Style, Text.Paragraphs[0].Style);
    }

    [Fact]
    public void A_corner_grip_resizes_and_shift_keeps_the_proportions()
    {
        _d.Select([_a.Id]);
        Assert.Equal(Grip.BottomRight, _d.GripAt(new PointD(30, 30), Reach));

        DragFrom(new PointD(30, 30), new PointD(50, 35));
        Assert.Equal(new RectD(10, 10, 40, 25), Round(Box(_a.Id)));

        DragFrom(new PointD(50, 35), new PointD(90, 40), DragKeys.Shift);
        Assert.Equal(new RectD(10, 10, 80, 50), Round(Box(_a.Id)));
    }

    [Fact]
    public void Just_outside_a_corner_turns_the_selection_and_shift_snaps_to_15_degrees()
    {
        _d.Select([_a.Id]);
        Assert.Equal(Grip.Rotate, _d.GripAt(new PointD(33, 33), Reach));

        // From the bottom-right corner to straight below the centre (20, 20): a turn of 45°; 44° with shift → 45°.
        DragFrom(new PointD(33, 33), new PointD(20.4, 38.4), DragKeys.Shift);

        Assert.Equal(45, T.FindLayer(_a.Id)!.Transform.Rotation, 6);
        Assert.Equal(20, Box(_a.Id).Centre.X, 3);
    }

    [Fact]
    public void Cancelling_a_drag_puts_everything_back()
    {
        var before = T;
        _d.Press(new PointD(15, 15), DragKeys.None, Reach);
        _d.DragTo(new PointD(60, 60), DragKeys.None, Reach);

        _d.Cancel();

        Assert.Equal(before, T);
        Assert.False(_d.IsDragging);
    }

    [Fact]
    public void Nudging_deleting_grouping_and_ungrouping_act_on_the_selection()
    {
        _d.Select([_a.Id, _b.Id]);
        _d.Nudge(1, 0);
        Assert.Equal(11, Box(_a.Id).X, 3);

        _d.Group();
        var group = Assert.Single(_d.Selection);
        Assert.IsType<GroupLayer>(T.FindLayer(group));

        _d.Ungroup();
        Assert.Equal([_a.Id, _b.Id], _d.Selection);

        _d.Select([_b.Id]);
        _d.DeleteSelection();
        Assert.Null(T.FindLayer(_b.Id));
        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void The_selection_frame_follows_a_turned_layer_and_surrounds_several()
    {
        _c.UpdateLayer(_d.TemplateId, _a.Id, l => l with { Transform = l.Transform with { Rotation = 90 } });
        _d.Select([_a.Id]);
        Assert.True(_d.Frame!.CanResize);
        Assert.Equal((10.0, 30.0), (Math.Round(_d.Frame.Corners[1].X, 3), Math.Round(_d.Frame.Corners[1].Y, 3))); // the top-right corner turned down

        _d.Select([_a.Id, _b.Id]);
        Assert.False(_d.Frame!.CanResize);
        Assert.Equal(new PointD(120, 120), _d.Frame.Corners[2]);
    }

    private static RectD Round(RectD r) => new(Math.Round(r.X, 2), Math.Round(r.Y, 2), Math.Round(r.Width, 2), Math.Round(r.Height, 2));

    [Fact]
    public void The_pen_draws_corners_by_clicking_and_closes_on_the_first_anchor_as_one_undo_step()
    {
        _d.Tool = DesignTool.Pen;
        foreach (var p in new[] { new PointD(200, 10), new PointD(240, 10), new PointD(240, 50), new PointD(200, 10) })
        {
            _d.Press(p, DragKeys.None, Reach);
            _d.Release();
        }

        var path = Assert.IsType<PathLayer>(T.Layers[^1]);
        Assert.True(path.Path.Figures[0].Closed);
        Assert.Equal(3, PathEdits.Anchors(path.Path)[0].Anchors.Count);
        Assert.NotNull(path.Fill);
        Assert.Equal([path.Id], _d.Selection);
        Assert.Null(_d.PenAnchors);

        _s.Document.Undo();
        Assert.Equal(2, T.Layers.Count);
    }

    [Fact]
    public void Dragging_with_the_pen_pulls_out_handles_and_another_tool_ends_an_open_path()
    {
        _d.Tool = DesignTool.Pen;
        _d.Press(new PointD(200, 10), DragKeys.None, Reach);
        _d.Release();
        _d.Press(new PointD(240, 10), DragKeys.None, Reach);
        _d.DragTo(new PointD(250, 20), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal(new PointD(230, 0), _d.PenAnchors![1].In);

        _d.Tool = DesignTool.Select;

        var path = Assert.IsType<PathLayer>(T.Layers[^1]);
        Assert.False(path.Path.Figures[0].Closed);
        Assert.Null(path.Fill);
        Assert.IsType<CubicSegment>(path.Path.Figures[0].Segments[0]);
    }

    [Fact]
    public void The_pen_adds_an_anchor_on_a_selected_paths_segment_and_deletes_one_it_clicks()
    {
        var layer = PathEdits.NewPath("Line", [Anchor.Corner(new PointD(200, 100)), Anchor.Corner(new PointD(260, 100)), Anchor.Corner(new PointD(260, 160))], false, null, NewShapes.Stroke);
        _c.AddLayer(_d.TemplateId, layer);
        _d.Select([layer.Id]);
        _d.Tool = DesignTool.Pen;
        int Count() => PathEdits.Anchors(((PathLayer)T.FindLayer(layer.Id)!).Path)[0].Anchors.Count;

        _d.Press(new PointD(230, 100.5), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal(4, Count());

        _d.Press(new PointD(260, 100), DragKeys.None, Reach); // a middle anchor: an end would carry the path on
        _d.Release();
        Assert.Equal(3, Count());
        Assert.Null(_d.PenAnchors);
    }

    [Fact]
    public void Direct_selection_drags_one_anchor_and_delete_removes_it()
    {
        var layer = PathEdits.NewPath("Line", [Anchor.Corner(new PointD(200, 100)), Anchor.Corner(new PointD(260, 100)), Anchor.Corner(new PointD(260, 160))], false, null, NewShapes.Stroke);
        _c.AddLayer(_d.TemplateId, layer);
        _d.Select([layer.Id]);
        _d.Tool = DesignTool.DirectSelect;

        DragFrom(new PointD(260, 100), new PointD(280, 90));

        Assert.Equal(new AnchorRef(layer.Id, 0, 1), _d.SelectedAnchor);
        var anchors = _d.EditablePaths.Single().Figures[0].Anchors;
        Assert.Equal(280, anchors[1].At.X, 2);
        Assert.Equal(90, anchors[1].At.Y, 2);
        Assert.Equal(200, anchors[0].At.X, 2);

        DragFrom(new PointD(260, 160), new PointD(260, 170));
        _d.DeleteSelection();
        Assert.Equal(2, _d.EditablePaths.Single().Figures[0].Anchors.Count);
    }

    [Fact]
    public void Only_the_selection_tool_shows_resize_grips()
    {
        _d.Select([_a.Id]);
        Assert.True(_d.Frame!.CanResize);

        _d.Tool = DesignTool.DirectSelect;
        Assert.False(_d.Frame!.CanResize);
        Assert.True(_d.GripAt(_d.Frame.Corners[2], Reach) is Grip.None or Grip.Body);
    }

    [Fact]
    public void Direct_selection_picks_a_layer_inside_a_group()
    {
        _d.SelectAll();
        _d.Group();
        _d.Tool = DesignTool.DirectSelect;

        _d.Press(new PointD(105, 105), DragKeys.None, Reach);
        _d.Release();

        Assert.Equal([_b.Id], _d.Selection);
    }

    [Fact]
    public void Fill_and_outline_change_every_selected_shape_and_shapes_in_selected_groups()
    {
        _d.SelectAll();
        _d.Group();
        var red = new SolidPaint(RgbColour.FromHex("#FF0000"));

        _d.SetFill(red);
        _d.SetStroke(_ => null);

        Assert.All(new[] { _a.Id, _b.Id }, id =>
        {
            var r = (RectangleLayer)T.FindLayer(id)!;
            Assert.Equal(red, r.Fill);
            Assert.Null(r.Stroke);
        });
    }

    [Fact]
    public void Corner_radius_is_kept_to_half_the_shorter_side()
    {
        _d.Select([_a.Id]);

        _d.SetCornerRadius(Length.Point(50));

        Assert.Equal(10, ((RectangleLayer)T.FindLayer(_a.Id)!).CornerRadius.Points, 3);
    }

    [Fact]
    public void A_clipping_mask_uses_the_topmost_shape_and_releasing_puts_it_back()
    {
        _d.Select([_a.Id, _b.Id]);

        _d.MakeClippingMask();

        var group = Assert.IsType<GroupLayer>(Assert.Single(T.Layers));
        Assert.True(group.Clips);
        Assert.Equal([_b.Id, _a.Id], group.Layers.Select(l => l.Id));
        Assert.Equal([group.Id], _d.Selection);
        var mask = Assert.IsAssignableFrom<ShapeLayer>(group.Layers[0]);
        Assert.Null(mask.Fill);
        Assert.Null(mask.Stroke);

        _d.ReleaseClippingMask();
        group = Assert.IsType<GroupLayer>(Assert.Single(T.Layers));
        Assert.False(group.Clips);
        Assert.Equal([_a.Id, _b.Id], group.Layers.Select(l => l.Id));
    }

    [Fact]
    public void A_placed_picture_sits_centred_on_top_at_its_natural_size_and_is_selected()
    {
        _d.Tool = DesignTool.Pen;
        var undo = _s.Document.UndoCount;

        _d.PlacePicture("frame.png", "frame", Length.Millimetre(20), Length.Millimetre(10));

        var placed = Assert.IsType<ImageLayer>(T.Layers[^1]);
        Assert.Equal(("frame.png", "frame"), (placed.Asset, placed.Name));
        Assert.Equal((Length.Millimetre(20), Length.Millimetre(10)), (placed.Width, placed.Height));
        Assert.Equal((T.Size.Width - Length.Millimetre(20)) / 2, placed.Transform.X);
        Assert.Equal((T.Size.Height - Length.Millimetre(10)) / 2, placed.Transform.Y);
        Assert.Equal([placed.Id], _d.Selection);
        Assert.Equal(DesignTool.Select, _d.Tool);
        Assert.Equal(undo + 1, _s.Document.UndoCount);
        Assert.Equal(EditLabels.PlaceGraphic, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_placed_drawing_keeps_its_layers_and_is_centred_by_its_page()
    {
        var drawing = GroupLayer.Create("logo", RectangleLayer.Create("dot", Length.Zero, Length.Zero, Length.Point(4), Length.Point(4)));

        _d.PlaceDrawing(drawing, Length.Point(40), Length.Point(20));

        var placed = Assert.IsType<GroupLayer>(T.Layers[^1]);
        Assert.Equal("logo", placed.Name);
        Assert.Equal("dot", Assert.Single(placed.Layers).Name);
        Assert.Equal((T.Size.Width - Length.Point(40)) / 2, placed.Transform.X);
        Assert.Equal((T.Size.Height - Length.Point(20)) / 2, placed.Transform.Y);
        Assert.Equal([placed.Id], _d.Selection);

        _s.Document.Undo();
        Assert.DoesNotContain(T.Layers, l => l.Id == placed.Id);
    }
    [Fact]
    public void Dragging_art_with_direct_selection_moves_it_in_its_frame_for_that_card_only()
    {
        var frame = ArtFrameLayer.Create("Art", Length.Point(200), Length.Point(0), Length.Point(100), Length.Point(50));
        _c.AddLayer(_d.TemplateId, frame);
        var card = _s.CardIds[0];
        var before = T;
        _d.Tool = DesignTool.DirectSelect;

        // 600 × 300 pixels at 300 ppi is 144 × 72 points; filling the 100 × 50 frame it is 100 × 50, at its top-left.
        _d.Art = new PreviewArt(card, 600, 300, 300);
        Assert.Equal(new ArtCrop(default, 100.0 / 144), _d.CurrentCrop(frame));

        var undo = _s.Document.UndoCount;
        DragFrom(new PointD(210, 10), new PointD(205, 13));

        var crop = _s.Document.Current.Cards[card].Art?.Crop;
        Assert.Equal(-5, crop!.Offset.X.Points, 6);
        Assert.Equal(3, crop.Offset.Y.Points, 6);
        Assert.Equal(100.0 / 144, crop.Scale, 6);
        Assert.Equal(before, T); // the template didn't move
        Assert.Null(_s.Document.Current.Cards[_s.CardIds[1]].Art);
        Assert.Equal((undo + 1, EditLabels.PlaceArt), (_s.Document.UndoCount, _s.Document.UndoLabel));
    }

    [Fact]
    public void Without_art_to_move_direct_selection_moves_the_frame()
    {
        var frame = ArtFrameLayer.Create("Art", Length.Point(200), Length.Point(0), Length.Point(100), Length.Point(50));
        _c.AddLayer(_d.TemplateId, frame);
        _d.Tool = DesignTool.DirectSelect;

        DragFrom(new PointD(210, 10), new PointD(220, 10));

        Assert.Equal(210, Box(frame.Id).X, 6);
    }
}
