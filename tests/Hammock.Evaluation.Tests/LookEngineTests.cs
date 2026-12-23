using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

public sealed class LookEngineTests
{
    private static readonly FieldDef Cost = new(FieldId.New(), "Cost", FieldType.Number, []);
    private static readonly FieldDef Name = new(FieldId.New(), "Name", FieldType.Text, []);
    private static readonly Schema Fields = new([Cost, Name]);

    private static readonly Length Mm1 = Length.Millimetre(1);

    private readonly LookNode _in = Node(NodeCatalogue.LayerIn);
    private readonly LookNode _alpha = Node("picture.alpha");
    private readonly LookNode _offset = Node("picture.offset").Set("X", new LengthSetting(Length.Millimetre(0.5m)));
    private readonly LookNode _blur = Node("picture.blur").Set("Radius", new LengthSetting(Length.Millimetre(2)));
    private readonly LookNode _fill = Node("picture.fill").Set("Opacity", new NumberSetting(50));
    private readonly LookNode _behind = Node("picture.blend");
    private readonly LookNode _out = Node(NodeCatalogue.LookOut);

    private static LookNode Node(string kind) => new(NodeId.New(), kind, default);

    private static LookLink Wire(LookNode from, string output, LookNode to, string input) => new(from.Id, output, to.Id, input);

    private static Card CardWith(decimal? cost = null, string? name = null) =>
        Card.Create(SetId.New()).With(Cost.Id, cost is { } c ? new NumberValue(c) : null).With(Name.Id, name is { } n ? new TextValue(n) : null);

    private static LookResult Evaluate(LookGraph graph, Card? card = null) =>
        LookEngine.Evaluate(graph, new LookContext(card ?? CardWith(), Fields, v => v switch
        {
            TextValue t => t.Text,
            NumberValue n => n.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => v.ToString()!,
        }));

    // Layer → alpha → offset → blur → fill → blend (below); layer → blend (above); blend → out.
    private LookGraph Shadow() =>
        new([_in, _alpha, _offset, _blur, _fill, _behind, _out], [
            Wire(_in, "Picture", _alpha, "Picture"),
            Wire(_alpha, "Picture", _offset, "Picture"),
            Wire(_offset, "Picture", _blur, "Picture"),
            Wire(_blur, "Picture", _fill, "Picture"),
            Wire(_fill, "Picture", _behind, "Below"),
            Wire(_in, "Picture", _behind, "Above"),
            Wire(_behind, "Picture", _out, "Look"),
        ]);

    private static BlendEffect ShadowEffect(Length x, Length radius) =>
        new BlendEffect(
            new FillEffect(new BlurEffect(new OffsetEffect(new AlphaEffect(LayerPicture.Instance), x, Mm1), radius), RgbColour.Black, 0.5),
            LayerPicture.Instance,
            LookBlend.Normal,
            1);

    [Fact]
    public void A_drop_shadow_graph_gives_the_effect_it_describes()
    {
        var result = Evaluate(Shadow());

        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(2)), result.Effect);
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void A_graph_with_no_look_output_or_one_that_changes_nothing_draws_the_layer_as_it_is()
    {
        Assert.Null(Evaluate(Shadow().RemoveNodes([_out.Id])).Effect);
        Assert.Null(Evaluate(new LookGraph([_in, _out], [Wire(_in, "Picture", _out, "Look")])).Effect);
        Assert.Equal(EmptyPicture.Instance, Evaluate(new LookGraph([_out], [])).Effect);
    }

    [Fact]
    public void A_card_field_can_drive_a_setting_so_each_card_looks_different()
    {
        var cost = Node("card.field").Set("Field", new FieldSetting(Cost.Id));
        var toLength = Node("value.number-to-length");
        var graph = Shadow().AddNode(cost).AddNode(toLength)
            .Connect(Wire(cost, "Number", toLength, "Number"))
            .Connect(Wire(toLength, "Length", _blur, "Radius"));

        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(3)), Evaluate(graph, CardWith(cost: 3)).Effect);
        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(5)), Evaluate(graph, CardWith(cost: 5)).Effect);
        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Zero), Evaluate(graph, CardWith()).Effect);
    }

    [Fact]
    public void The_same_card_always_gives_the_same_look()
    {
        var card = CardWith(cost: 2, name: "Goblin");

        Assert.Equal(Evaluate(Shadow(), card), Evaluate(Shadow(), card), new ResultComparer());
    }

    [Fact]
    public void A_muted_node_passes_its_picture_through()
    {
        var graph = Shadow().UpdateNode(_blur.Id, n => n with { Muted = true });

        var result = Evaluate(graph);

        var blend = Assert.IsType<BlendEffect>(result.Effect);
        Assert.Equal(new FillEffect(new OffsetEffect(new AlphaEffect(LayerPicture.Instance), Length.Millimetre(0.5m), Mm1), RgbColour.Black, 0.5), blend.Below);
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void A_node_of_a_kind_not_known_passes_its_first_wired_input_through_and_is_named()
    {
        var future = Node("picture.from-a-newer-hammock");
        var graph = Shadow().AddNode(future)
            .Connect(Wire(_alpha, "Picture", future, "Source"))
            .Connect(Wire(future, "Result", _offset, "Picture"));

        var result = Evaluate(graph);

        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(2)), result.Effect);
        Assert.Equal([new LookProblem([], future.Id, LookProblemKind.UnknownKind)], result.Problems);
    }

    [Fact]
    public void A_field_that_is_gone_or_holds_no_number_lets_its_reader_use_its_own_value()
    {
        var missing = Node("card.field").Set("Field", new FieldSetting(FieldId.New()));
        var name = Node("card.field").Set("Field", new FieldSetting(Name.Id));
        var toLength = Node("value.number-to-length");
        var graph = Shadow().AddNode(missing).AddNode(name).AddNode(toLength)
            .Connect(Wire(missing, "Number", toLength, "Number"))
            .Connect(Wire(toLength, "Length", _blur, "Radius"));

        var gone = Evaluate(graph, CardWith(name: "Goblin"));
        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Zero), gone.Effect);
        Assert.Contains(new LookProblem([], missing.Id, LookProblemKind.NoField), gone.Problems);

        var words = Evaluate(graph.Connect(Wire(name, "Number", toLength, "Number")), CardWith(name: "Goblin"));
        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Zero), words.Effect);
        Assert.Contains(new LookProblem([], name.Id, LookProblemKind.NoValue), words.Problems);
    }

    [Fact]
    public void A_sum_with_no_answer_passes_its_first_number_through()
    {
        var divide = Node("value.math").Set("Operation", new ChoiceSetting("divide")).Set("A", new NumberSetting(80));
        var graph = Shadow().AddNode(divide).Connect(Wire(divide, "Result", _fill, "Opacity"));

        var result = Evaluate(graph);

        // Nothing is wired into A, so there's nothing to pass through: the fill uses its own opacity.
        Assert.Equal(0.5, ((FillEffect)((BlendEffect)result.Effect!).Below).Opacity);
        Assert.Equal([new LookProblem([], divide.Id, LookProblemKind.NoAnswer)], result.Problems);
    }

    [Fact]
    public void A_choice_the_kind_doesnt_have_is_named_and_the_node_passes_through()
    {
        var graph = Shadow().UpdateNode(_behind.Id, n => n.Set("Mode", new ChoiceSetting("dissolve")));

        var result = Evaluate(graph);

        Assert.Equal(new FillEffect(new BlurEffect(new OffsetEffect(new AlphaEffect(LayerPicture.Instance), Length.Millimetre(0.5m), Mm1), Length.Millimetre(2)), RgbColour.Black, 0.5), result.Effect);
        Assert.Equal([new LookProblem([], _behind.Id, LookProblemKind.UnknownChoice)], result.Problems);
    }

    [Fact]
    public void A_wire_of_the_wrong_type_is_ignored_and_named()
    {
        var number = Node("value.number").Set("Number", new NumberSetting(7));
        var graph = Shadow().AddNode(number) with { Links = Shadow().Links.Add(Wire(number, "Number", _blur, "Radius")) };

        var result = Evaluate(graph);

        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(2)), result.Effect);
        Assert.Equal([new LookProblem([], _blur.Id, LookProblemKind.WrongType)], result.Problems);
    }

    [Fact]
    public void A_group_works_as_the_nodes_inside_it_did()
    {
        var (graph, group) = Shadow().Group([_alpha.Id, _offset.Id, _blur.Id, _fill.Id], "Drop shadow", Types);

        Assert.Equal(Evaluate(Shadow()).Effect, Evaluate(graph).Effect);
        Assert.Equal(ShadowEffect(Length.Millimetre(0.5m), Length.Millimetre(2)).ToString(), Evaluate(graph).Effect!.ToString());

        var muted = Evaluate(graph.UpdateNode(group, n => n with { Muted = true }));
        Assert.Equal(new BlendEffect(LayerPicture.Instance, LayerPicture.Instance, LookBlend.Normal, 1), muted.Effect);
    }

    [Fact]
    public void A_problem_inside_a_group_names_its_path()
    {
        var (graph, group) = Shadow().Group([_alpha.Id, _offset.Id, _blur.Id, _fill.Id], "Drop shadow", Types);
        var future = Node("future.kind");
        graph = graph.Within([group], g => g.AddNode(future)
            .Connect(Wire(_blur, "Picture", future, "In"))
            .Connect(Wire(future, "Out", _fill, "Picture")));

        var result = Evaluate(graph);

        var problem = Assert.Single(result.Problems);
        Assert.Equal([group], problem.Path);
        Assert.Equal(LookProblemKind.UnknownKind, problem.Kind);
    }

    [Fact]
    public void Only_nodes_that_feed_the_look_are_worked_out()
    {
        var unused = Node("value.math").Set("Operation", new ChoiceSetting("divide"));

        Assert.Empty(Evaluate(Shadow().AddNode(unused)).Problems);
    }

    [Fact]
    public void The_catalogue_says_which_wires_fit()
    {
        var graph = Shadow();

        Assert.True(NodeCatalogue.CanConnect(graph, Wire(_in, "Picture", _out, "Look")));
        Assert.False(NodeCatalogue.CanConnect(graph, Wire(_in, "Picture", _blur, "Radius")));
        Assert.False(NodeCatalogue.CanConnect(graph, Wire(_out, "Look", _blur, "Picture")));
        Assert.False(NodeCatalogue.CanConnect(graph, Wire(_behind, "Picture", _alpha, "Picture")));
        Assert.All(NodeCatalogue.All, k => Assert.Equal(k.Inputs.Count, k.Inputs.Select(p => p.Name).Distinct().Count()));
    }

    private PortType Types(LookLink link) => NodeCatalogue.OutputType(Shadow(), link.From, link.Output) ?? PortType.Picture;

    private sealed class ResultComparer : IEqualityComparer<LookResult>
    {
        public bool Equals(LookResult? x, LookResult? y) => Equals(x?.Effect, y?.Effect) && x!.Problems.SequenceEqual(y!.Problems);

        public int GetHashCode(LookResult obj) => obj.Effect?.GetHashCode() ?? 0;
    }
}
