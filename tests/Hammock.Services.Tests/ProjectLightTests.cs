using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class ProjectLightTests
{
    [Fact]
    public void Changing_the_projects_foil_is_one_undoable_step_and_a_height_of_nothing_is_refused()
    {
        var document = new Document(Project.Create("Game", "Base"));
        var templates = new TemplateCommands(document);
        var gold = ProjectFinishes.Default with { Foil = FoilKind.Gold };

        templates.SetFinishes(gold);
        templates.SetFinishes(gold); // nothing changed, so nothing to undo
        Assert.Equal(gold, document.Current.Finishes);
        Assert.ThrowsAny<Exception>(() => templates.SetFinishes(gold with { Height = Length.Zero }));
        Assert.Equal(gold, document.Current.Finishes);

        document.Undo();
        Assert.Equal(ProjectFinishes.Default, document.Current.Finishes);
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void Moving_the_project_light_is_one_undoable_step_kept_within_its_range()
    {
        var document = new Document(Project.Create("Game", "Base"));
        var looks = new LookCommands(new TemplateCommands(document));

        looks.SetLight(new GlobalLight(45, 120));
        Assert.Equal(new GlobalLight(45, 90), document.Current.Light);

        looks.SetLight(new GlobalLight(45, 90));
        document.Undo();
        Assert.Equal(GlobalLight.Default, document.Current.Light);
    }

    [Fact]
    public void A_light_given_its_own_starts_from_the_shared_one_in_one_undoable_step_and_a_direction_takes_only_the_angle()
    {
        var document = new Document(Project.Create("Game", "Base"));
        var templates = new TemplateCommands(document);
        var looks = new LookCommands(templates);
        looks.SetLight(new GlobalLight(157.2m, 14));
        var template = templates.NewTemplate(document.Current.Sets[0].Id, "Frame");
        var layer = RectangleLayer.Create("Box", Length.Zero, Length.Zero, Length.Inch(1), Length.Inch(1));
        templates.AddLayer(template, layer);
        var light = new LookNode(NodeId.New(), NodeCatalogue.Light, new PanelPoint(0, 0));
        var direction = new LookNode(NodeId.New(), NodeCatalogue.Direction, new PanelPoint(0, 0));
        document.Edit("Add", t => t.UpdateTemplate(template, x => x.SetLook(layer.Id, new LookGraph([light, direction], []))));
        var before = document.Current;
        Assert.Equal(0, SharedLight.OtherLayers(before, template, layer.Id));
        Assert.Equal(1, SharedLight.OtherLayers(before, template, LayerId.New()));

        looks.GiveOwnLight(template, layer.Id, [], light.Id);
        looks.GiveOwnLight(template, layer.Id, [], direction.Id);

        var look = document.Current.Templates[template].LookOf(layer.Id)!;
        Assert.False(SharedLight.IsUsedBy(look));
        Assert.Equal(new NumberSetting(157.2m), look.Find(light.Id)!.SettingOf("Angle"));
        Assert.Equal(new NumberSetting(14), look.Find(light.Id)!.SettingOf("Altitude"));
        Assert.Equal(new NumberSetting(157.2m), look.Find(direction.Id)!.SettingOf("Angle"));
        Assert.Null(look.Find(direction.Id)!.SettingOf("Altitude"));
        document.Undo();
        document.Undo();
        Assert.Same(before, document.Current);
    }
}
