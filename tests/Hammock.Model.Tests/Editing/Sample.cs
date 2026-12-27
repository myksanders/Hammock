using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

/// <summary>A small game used by the editing tests: six fields, one set, some cards.</summary>
internal sealed class Sample
{
    public Sample(int cards = 3)
    {
        var project = Project.Create("Sample game", "Core set");
        Set = project.Sets[0].Id;
        project = project with { Schema = new Schema([Name, Cost, Type, Keywords, Rules, Rare]) };
        var builder = project.Cards.ToBuilder();
        for (var i = 0; i < cards; i++)
        {
            var card = Card.Create(Set)
                .With(Name.Id, new TextValue($"Card {i}"))
                .With(Cost.Id, new NumberValue(i % 5))
                .With(Type.Id, new ChoiceValue(i % 2 == 0 ? "Unit" : "Spell"));
            builder.Add(card.Id, card);
        }

        Document = new Document(project with { Cards = builder.ToImmutable() });
        CardIds = [.. Document.Current.Cards.Keys];
    }

    public FieldDef Name { get; } = FieldDef.Create("Name", FieldType.Text);

    public FieldDef Cost { get; } = FieldDef.Create("Cost", FieldType.Number);

    public FieldDef Type { get; } = FieldDef.Create("Type", FieldType.Choice, "Unit", "Spell");

    public FieldDef Keywords { get; } = FieldDef.Create("Keywords", FieldType.MultiChoice, "Fast", "Flying", "Guard");

    public FieldDef Rules { get; } = FieldDef.Create("Rules", FieldType.MultilineText);

    public FieldDef Rare { get; } = FieldDef.Create("Rare", FieldType.YesNo);

    public SetId Set { get; }

    public Document Document { get; }

    public ImmutableArray<CardId> CardIds { get; }

    /// <summary>A description of everything in a project, built from its content alone.</summary>
    public static string Fingerprint(Project project)
    {
        var text = new StringBuilder();
        text.Append(project.Name).Append('\n');
        foreach (var f in project.Schema.Fields)
        {
            text.Append(CultureInfo.InvariantCulture, $"F {f.Id} {f.Name} {f.Type} [{string.Join('|', f.Choices)}]\n");
        }

        foreach (var s in project.Sets)
        {
            text.Append(CultureInfo.InvariantCulture, $"S {s.Id} {s.Name} {s.CardSize} {s.Template} {s.TemplateRules}\n");
        }

        if (!project.Art.IsNone)
        {
            text.Append(CultureInfo.InvariantCulture, $"A {project.Art.Folder} {project.Art.Pattern}\n");
        }

        foreach (var w in project.Swatches)
        {
            text.Append(CultureInfo.InvariantCulture, $"W {w}\n");
        }

        if (project.Light != Model.Templates.GlobalLight.Default)
        {
            text.Append(CultureInfo.InvariantCulture, $"L {project.Light.Angle} {project.Light.Altitude}\n");
        }

        if (project.Finishes != Model.Templates.ProjectFinishes.Default)
        {
            text.Append(CultureInfo.InvariantCulture, $"O {project.Finishes}\n");
        }

        foreach (var p in project.ParagraphStyles)
        {
            text.Append(CultureInfo.InvariantCulture, $"P {p}\n");
        }

        foreach (var y in project.Symbols)
        {
            text.Append(CultureInfo.InvariantCulture, $"Y {y} {y.Placement} {y.Scale} {y.Tint}\n");
        }

        foreach (var k in project.Keywords)
        {
            text.Append(CultureInfo.InvariantCulture, $"K {k} [{string.Join('|', k.Spellings)}] {k.Reminder} {k.ShowReminder}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"R {project.ReminderStyle}\n");
        foreach (var r in project.TextRules)
        {
            text.Append(CultureInfo.InvariantCulture, $"X {r} {r.IgnoreCase} {r.Enabled} [{string.Join('|', r.Templates ?? [])}] {r.Templates is null}\n");
        }


        foreach (var s in project.PrintSetups)
        {
            text.Append(CultureInfo.InvariantCulture, $"PS {s} sets=[{string.Join('|', s.Sets)}] only=[{string.Join('|', s.Only?.AllOf ?? [])}]\n");
        }

        foreach (var t in project.Templates.Values)
        {
            text.Append(CultureInfo.InvariantCulture, $"T {t} {t.Reminders} [{string.Join('|', t.Guides)}] back={t.Back}\n");
        }

        foreach (var c in project.Cards.Values)
        {
            text.Append(CultureInfo.InvariantCulture, $"C {c.Id} {c.Set}");
            foreach (var (field, value) in c.Values.OrderBy(kv => kv.Key))
            {
                var shown = value is MultiChoiceValue m ? string.Join('|', m.Choices) : value.ToString();
                text.Append(CultureInfo.InvariantCulture, $" {field}={shown}");
            }

            if (c.Art is { } art)
            {
                text.Append(CultureInfo.InvariantCulture, $" art={art.File} {art.Crop}");
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}
