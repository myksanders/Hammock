using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class ProjectLightTests
{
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
}
