using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

/// <summary>A valid template for <see cref="Sample"/>'s game: a background, a title bound to Name, and a rule on Type.</summary>
internal sealed class TemplateSample
{
    public TemplateSample(Sample sample)
    {
        var mm = Length.Millimetre;
        Background = RectangleLayer.Create("Background", Length.Zero, Length.Zero, mm(63), mm(88), new SolidPaint(RgbColour.White));
        Title = TextLayer.Create("Title", mm(5), mm(5), mm(53), mm(8), [new FieldText(sample.Name.Id)]);
        Template = Template.Create("Unit frame", PhysicalSize.Cards.Poker).AddLayer(Background).AddLayer(Title) with
        {
            Rules =
            [
                new VariantRule(
                    Condition.Where(Clause.Is(sample.Type.Id, new ChoiceValue("Spell"))),
                    [new SetFill(Background.Id, new SolidPaint(RgbColour.FromHex("#3355AA")))]),
            ],
        };
    }

    public RectangleLayer Background { get; }

    public TextLayer Title { get; }

    public Template Template { get; }

    /// <summary>Adds the template to the sample's project and makes it the core set's template.</summary>
    public void AddTo(Sample sample) => sample.Document.Edit("Add template", t =>
    {
        t.AddTemplate(Template);
        t.UpdateSet(t.Project.FindSet(sample.Set)! with { Template = Template.Id });
    });
}
