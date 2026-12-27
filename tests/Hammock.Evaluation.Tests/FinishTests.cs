using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>Which finishes a card's steps bring, from the Finish row, looks and rules (ADR 0062).</summary>
public sealed class FinishTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;

    public FinishTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
    }

    private Project P => _s.Document.Current;

    private LayerId First => _t.Template.Layers[0].Id;

    private DisplayList Evaluate(int card = 0) => CardEvaluator.Evaluate(P, P.Cards[_s.CardIds[card]])!;

    private void Change(Func<Template, Template> change) => _s.Document.Edit("Finish", t => t.UpdateTemplate(_t.Template.Id, change));

    [Fact]
    public void A_card_without_finishes_has_none_to_show()
    {
        Assert.Null(Evaluate().Finishes);
        Assert.False(FinishUse.Any(P));

        // Letting finishes through brings none.
        Change(t => t.UpdateLayer(First, l => l with { LetsFinishesThrough = true }));
        Assert.Null(Evaluate().Finishes);
        Assert.False(FinishUse.Any(P));
        Assert.True(Evaluate().Ops[0].Finish!.LetsThrough);
    }

    [Fact]
    public void A_layers_finish_row_covers_what_the_layer_covers_on_the_projects_stock()
    {
        var stock = ProjectFinishes.Default with { Foil = FoilKind.Gold };
        _s.Document.Edit("Foil", t => t.SetFinishes(stock));
        Change(t => t.UpdateLayer(First, l => l with { Finish = LayerFinish.Foil | LayerFinish.Raised }));

        var list = Evaluate();

        var finish = list.Ops[0].Finish!;
        Assert.Equal(StepFinish.Everywhere, finish.Foil);
        Assert.Null(finish.Gloss);
        Assert.Equal(StepFinish.Raised, finish.Height);
        Assert.Equal(First, finish.Layer);
        Assert.Equal(stock, list.Finishes!.Stock);
        Assert.Equal(P.Light, list.Finishes.Light);
        Assert.Null(list.Ops[1].Finish);
        Assert.True(FinishUse.Any(P));
    }

    [Fact]
    public void A_rule_changes_the_finish_of_the_cards_it_is_for()
    {
        var unit = Clause.Is(_s.Type.Id, new ChoiceValue("Unit"));
        Change(t => t with { Rules = [.. t.Rules, new VariantRule(Condition.Where(unit), [new SetFinish(First, LayerFinish.Gloss)])] });

        Assert.Equal(StepFinish.Everywhere, Evaluate(0).Ops[0].Finish!.Gloss);
        Assert.Null(Evaluate(1).Finishes);
        Assert.True(FinishUse.Any(P));
    }

    [Theory]
    [InlineData(BuiltInRecipes.FoilEdge, Finish.Foil)]
    [InlineData(BuiltInRecipes.FoilSparkle, Finish.Foil)]
    [InlineData(BuiltInRecipes.Raised, Finish.Height)]
    public void A_muted_effect_gives_no_finish_of_its_own_but_passes_on_what_came_in(string key, Finish finish)
    {
        var name = finish.ToString();
        var (input, noise, output) = (new LookNode(NodeId.New(), NodeCatalogue.LayerIn, default), new LookNode(NodeId.New(), "picture.noise", default), new LookNode(NodeId.New(), NodeCatalogue.LookOut, default));
        var effect = BuiltInRecipes.All.Single(r => r.Key == key).Recipe.AsGroup(default);
        var alone = new LookGraph([input, noise, effect, output],
        [
            new LookLink(input.Id, "Picture", effect.Id, "Picture"), new LookLink(input.Id, "Shape", effect.Id, "Shape"),
            new LookLink(effect.Id, "Picture", output.Id, "Look"), new LookLink(effect.Id, name, output.Id, name),
        ]);
        alone = key == BuiltInRecipes.FoilSparkle ? alone : alone.Disconnect(effect.Id, "Shape");
        Change(t => t.SetLook(First, alone));
        Assert.NotNull(Evaluate().Ops[0].Finish!.Of(finish));

        var muted = alone.UpdateNode(effect.Id, n => n with { Muted = true });
        Change(t => t.SetLook(First, muted));
        Assert.Null(Evaluate().Finishes);

        Change(t => t.SetLook(First, muted.Connect(new LookLink(noise.Id, "Picture", effect.Id, name))));
        Assert.IsType<NoiseEffect>(Evaluate().Ops[0].Finish!.Of(finish));
    }

    [Fact]
    public void What_is_wired_into_a_finish_of_the_look_wins_over_the_row()
    {
        LookNode Node(string kind) => new(NodeId.New(), kind, default);
        var (input, noise, output) = (Node(NodeCatalogue.LayerIn), Node("picture.noise"), Node(NodeCatalogue.LookOut));
        var look = new LookGraph([input, noise, output],
            [new LookLink(input.Id, "Picture", output.Id, "Look"), new LookLink(noise.Id, "Picture", output.Id, "Foil")]);
        Change(t => t.UpdateLayer(First, l => l with { Finish = LayerFinish.Foil | LayerFinish.Gloss }).SetLook(First, look));

        var finish = Evaluate().Ops[0].Finish!;

        Assert.IsType<NoiseEffect>(finish.Foil);
        Assert.NotNull(finish.Gloss);
        Assert.Equal([Finish.Foil], FinishUse.Wired(look));
        Assert.Empty(FinishUse.Wired(null));
    }

    [Fact]
    public void A_look_alone_can_finish_a_layer()
    {
        LookNode Node(string kind) => new(NodeId.New(), kind, default);
        var (input, output) = (Node(NodeCatalogue.LayerIn), Node(NodeCatalogue.LookOut));
        Change(t => t.SetLook(First, new LookGraph([input, output],
            [new LookLink(input.Id, "Picture", output.Id, "Look"), new LookLink(input.Id, "Picture", output.Id, "Height")])));

        Assert.Equal(LayerPicture.Instance, Evaluate().Ops[0].Finish!.Height);
        Assert.True(FinishUse.Any(P));
    }
}
