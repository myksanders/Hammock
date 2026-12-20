using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

public sealed class TemplateTreeTests
{
    private static readonly Length Ten = Length.Millimetre(10);

    private readonly RectangleLayer _background = RectangleLayer.Create("Background", Length.Zero, Length.Zero, Ten, Ten);
    private readonly EllipseLayer _gem = EllipseLayer.Create("Gem", Ten, Ten, Ten, Ten);
    private readonly GroupLayer _header;
    private readonly Template _template;

    public TemplateTreeTests()
    {
        _header = GroupLayer.Create("Header", _gem);
        _template = Template.Create("Unit", PhysicalSize.Cards.Poker).AddLayer(_background).AddLayer(_header);
    }

    [Fact]
    public void Layers_are_listed_depth_first_with_each_group_before_its_children()
    {
        Assert.Equal(["Background", "Header", "Gem"], _template.AllLayers().Select(l => l.Name));
        Assert.Equal(_header.Id, _template.ParentOf(_gem.Id)?.Id);
        Assert.Null(_template.ParentOf(_background.Id));
    }

    [Fact]
    public void A_layer_is_added_on_top_unless_an_index_is_given()
    {
        var title = TextLayer.Create("Title", Ten, Ten, Ten, Ten, [new LiteralText("Hi")]);

        Assert.Equal("Title", _template.AddLayer(title).Layers[^1].Name);
        Assert.Equal("Title", _template.AddLayer(title, index: 0).Layers[0].Name);
        Assert.Equal(["Gem", "Title"], ((GroupLayer)_template.AddLayer(title, _header.Id).Layers[1]).Layers.Select(l => l.Name));
    }

    [Fact]
    public void A_layer_cannot_be_added_twice_or_into_something_that_is_not_a_group()
    {
        Assert.Throws<ArgumentException>(() => _template.AddLayer(_gem));
        var other = RectangleLayer.Create("Other", Length.Zero, Length.Zero, Ten, Ten);
        Assert.Throws<InvalidOperationException>(() => _template.AddLayer(other, _background.Id));
    }

    [Fact]
    public void Updating_a_nested_layer_rebuilds_its_group_and_keeps_its_id()
    {
        var updated = _template.UpdateLayer(_gem.Id, l => l with { Opacity = 0.5 });

        Assert.Equal(0.5, updated.FindLayer(_gem.Id)!.Opacity);
        Assert.Same(_template.Layers[0], updated.Layers[0]);
        Assert.Throws<InvalidOperationException>(() => _template.UpdateLayer(_gem.Id, l => l with { Id = LayerId.New() }));
        Assert.Throws<KeyNotFoundException>(() => _template.UpdateLayer(LayerId.New(), l => l));
    }

    [Fact]
    public void Removing_a_group_removes_its_children_and_the_rule_changes_that_target_them()
    {
        var rule = new VariantRule(Condition.Always, [new ShowLayer(_gem.Id, false), new SetOpacity(_background.Id, 0.5)]);
        var removed = (_template with { Rules = [rule] }).RemoveLayer(_header.Id);

        Assert.Equal(["Background"], removed.AllLayers().Select(l => l.Name));
        Assert.Equal([new SetOpacity(_background.Id, 0.5)], removed.Rules[0].Changes);
    }

    [Fact]
    public void A_rule_left_with_no_changes_stays_so_its_condition_is_not_lost()
    {
        var rule = new VariantRule(Condition.Always, [new ShowLayer(_gem.Id, false)]);

        Assert.Single((_template with { Rules = [rule] }).RemoveLayer(_gem.Id).Rules);
    }

    [Fact]
    public void Moving_a_layer_takes_it_out_first_then_inserts_it()
    {
        var moved = _template.MoveLayer(_background.Id, _header.Id, 0);

        Assert.Equal(["Header", "Background", "Gem"], moved.AllLayers().Select(l => l.Name));
        var outOfGroup = _template.MoveLayer(_gem.Id, null, 0);
        Assert.Equal(["Gem", "Background", "Header"], outOfGroup.Layers.Select(l => l.Name));
        Assert.Empty(((GroupLayer)outOfGroup.Layers[2]).Layers);
    }

    [Fact]
    public void A_group_cannot_be_moved_into_itself()
    {
        var inner = GroupLayer.Create("Inner");
        var nested = _template.AddLayer(inner, _header.Id);

        Assert.Throws<InvalidOperationException>(() => nested.MoveLayer(_header.Id, _header.Id, 0));
        Assert.Throws<InvalidOperationException>(() => nested.MoveLayer(_header.Id, inner.Id, 0));
    }
}
