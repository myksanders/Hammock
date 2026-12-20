using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class LayerPanelEditsTests
{
    private static readonly Length Ten = Length.Point(10);

    private readonly RectangleLayer _a = RectangleLayer.Create("A", Ten, Ten, Ten * 2, Ten);
    private readonly RectangleLayer _b = RectangleLayer.Create("B", Ten * 5, Ten * 3, Ten, Ten * 2);
    private readonly EllipseLayer _c = EllipseLayer.Create("C", Ten * 10, Ten * 6, Ten, Ten);
    private readonly Template _t;

    public LayerPanelEditsTests() => _t = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(_a).AddLayer(_b).AddLayer(_c);

    private static string Order(Template t) => string.Join(" ", t.AllLayers().Select(l => l.Name));

    private static RectD Box(Template t, Layer l)
    {
        var r = LayerGeometry.CardBounds(t, l.Id);
        return new RectD(Math.Round(r.X, 3), Math.Round(r.Y, 3), Math.Round(r.Width, 3), Math.Round(r.Height, 3));
    }

    [Fact]
    public void Dropping_layers_above_or_below_a_row_puts_them_there_in_their_own_order()
    {
        Assert.Equal("B C A", Order(LayerPanelEdits.Move(_t, [_a.Id], _c.Id, DropPlace.Above)));
        Assert.Equal("B A C", Order(LayerPanelEdits.Move(_t, [_a.Id], _c.Id, DropPlace.Below)));
        Assert.Equal("B C A", Order(LayerPanelEdits.Move(_t, [_c.Id, _b.Id], _a.Id, DropPlace.Below)));
        Assert.Equal("B C A", Order(LayerPanelEdits.Move(_t, [_b.Id, _c.Id], _a.Id, DropPlace.Below)));
    }

    [Fact]
    public void Dropping_into_a_moved_folder_keeps_the_layer_where_it_was_on_the_card()
    {
        var (t, folder) = LayerPanelEdits.NewFolder(_t, [_c.Id], "Folder");
        t = TemplateEdits.Move(t, [folder], 30, 0);
        var before = Box(t, _a);

        var moved = LayerPanelEdits.Move(t, [_a.Id], folder, DropPlace.Into);

        Assert.Equal(folder, moved.ParentOf(_a.Id)?.Id);
        Assert.Equal("B Folder C A", Order(moved));
        Assert.Equal(before, Box(moved, _a));

        var out_ = LayerPanelEdits.Move(moved, [_a.Id], _b.Id, DropPlace.Below);
        Assert.Null(out_.ParentOf(_a.Id));
        Assert.Equal(before, Box(out_, _a));
    }

    [Fact]
    public void A_group_cannot_be_dropped_into_itself_and_a_clipping_mask_stays_at_the_bottom()
    {
        var (t, folder) = LayerPanelEdits.NewFolder(_t, [_a.Id, _b.Id], "Folder");
        Assert.Throws<InvalidOperationException>(() => LayerPanelEdits.Move(t, [folder], _a.Id, DropPlace.Above));
        Assert.Throws<InvalidOperationException>(() => LayerPanelEdits.Move(t, [_c.Id], _a.Id, DropPlace.Into));

        var (clipped, group) = TemplateEdits.MakeClippingMask(_t, [_a.Id, _b.Id], "Clip");
        // B, the topmost, became the mask.
        Assert.Throws<InvalidOperationException>(() => LayerPanelEdits.Move(clipped, [_c.Id], _b.Id, DropPlace.Below));
        Assert.Throws<InvalidOperationException>(() => LayerPanelEdits.Move(clipped, [_b.Id], _c.Id, DropPlace.Above));
        Assert.Equal(group, LayerPanelEdits.Move(clipped, [_c.Id], _b.Id, DropPlace.Above).ParentOf(_c.Id)?.Id);
    }

    [Fact]
    public void A_copy_sits_above_its_original_with_new_ids_and_the_same_bindings_conditions_and_rule_changes()
    {
        var field = FieldId.New();
        var when = Condition.Where(Clause.IsEmpty(field));
        var (t, folder) = LayerPanelEdits.NewFolder(_t, [_a.Id], "Folder");
        t = t.Bind(_a.Id, BoundProperty.Fill, field).ShowWhen(folder, when) with
        {
            Rules = [new VariantRule(when, [new SetOpacity(_a.Id, 0.5)])],
        };

        var (copied, copies) = LayerPanelEdits.Duplicate(t, [folder], name => name + " copy");

        var copy = Assert.IsType<GroupLayer>(copied.FindLayer(Assert.Single(copies)));
        Assert.Equal("Folder copy", copy.Name);
        Assert.True(copy.IsFolder);
        Assert.Equal("Folder A Folder copy A B C", Order(copied));
        var inner = Assert.Single(copy.Layers).Id;
        Assert.NotEqual(_a.Id, inner);
        Assert.Equal(field, copied.BindingOf(inner, BoundProperty.Fill));
        Assert.Equal(when, copied.ShowConditionOf(copy.Id));
        Assert.Equal(2, copied.Rules[0].Changes.Count);
        Assert.Contains(copied.Rules[0].Changes, c => c.Layer == inner);
    }

    [Fact]
    public void A_new_folder_with_nothing_selected_is_empty_and_on_top()
    {
        var (t, folder) = LayerPanelEdits.NewFolder(_t, [], "Folder");

        var made = Assert.IsType<GroupLayer>(t.Layers[^1]);
        Assert.Equal(folder, made.Id);
        Assert.True(made.IsFolder);
        Assert.Empty(made.Layers);
    }

    [Fact]
    public void Clicks_pick_layers_inside_folders_but_nothing_in_hidden_or_locked_ones()
    {
        var (t, folder) = LayerPanelEdits.NewFolder(_t, [_a.Id, _b.Id], "Folder");
        var insideA = new PointD(15, 15);

        Assert.Equal(_a.Id, LayerGeometry.HitTest(t, insideA));
        Assert.Equal([_a.Id, _b.Id, _c.Id], LayerGeometry.Pickable(t).Select(l => l.Id));

        var locked = t.UpdateLayer(folder, l => l with { Locked = true });
        Assert.Null(LayerGeometry.HitTest(locked, insideA));
        Assert.Equal([_c.Id], LayerGeometry.Pickable(locked).Select(l => l.Id));

        var (grouped, group) = TemplateEdits.Group(_t, [_a.Id, _b.Id], "Group");
        Assert.Equal(group, LayerGeometry.HitTest(grouped, insideA));
    }
}
