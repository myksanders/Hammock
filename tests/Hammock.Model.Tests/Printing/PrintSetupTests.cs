using Hammock.Model.Editing;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Printing;

public sealed class PrintSetupTests
{
    private readonly Sample _sample = new();

    private Document Document => _sample.Document;

    private Project Project => Document.Current;

    private PrintSetup Add(PrintSetup setup)
    {
        Document.Edit("Add setup", t => t.AddPrintSetup(setup));
        return setup;
    }

    [Fact]
    public void Hammocks_starting_setups_are_offered_by_every_project_and_follow_the_rules()
    {
        Assert.Equal(["Home US Letter", "Home A4", "One card per page"], Project.AllPrintSetups.Select(s => s.Name));
        Assert.All(PrintSetup.Starting, s =>
        {
            Assert.True(s.IsStarting);
            Assert.Empty(ProjectValidator.PrintSetupProblems(Project, s));
        });
        Assert.Empty(Project.PrintSetups);
    }

    [Fact]
    public void A_copy_of_a_starting_setup_is_the_projects_own_to_change()
    {
        var copy = Add(PrintSetup.Starting[1].Copy("Home A4, gaps") with { Spacing = CardSpacing.Gaps });

        Assert.False(copy.IsStarting);
        Assert.Equal(copy, Project.FindPrintSetup(copy.Id));
        Assert.Equal(PhysicalSize.Papers.A4, copy.Paper);

        Document.Undo();
        Assert.Empty(Project.PrintSetups);
    }

    [Fact]
    public void A_starting_setup_cant_be_changed_or_named_twice()
    {
        Assert.Throws<KeyNotFoundException>(() => Document.Edit("Change", t => t.UpdatePrintSetup(PrintSetup.Starting[0] with { Rows = 2 })));
        Assert.Throws<InvalidEditException>(() => Add(PrintSetup.Starting[0].Copy("home a4")));
    }

    [Fact]
    public void Landscape_turns_the_paper_whichever_way_it_was_given()
    {
        var setup = new PrintSetup(PrintSetupId.New(), "S") { Paper = PhysicalSize.Papers.A4, Orientation = SheetOrientation.Landscape };

        Assert.Equal(PhysicalSize.Papers.A4.Rotated, setup.Sheet);
        Assert.Equal(PhysicalSize.Papers.A4.Rotated, (setup with { Paper = PhysicalSize.Papers.A4.Rotated }).Sheet);
        Assert.Equal(PhysicalSize.Papers.A4, (setup with { Orientation = SheetOrientation.Portrait, Paper = PhysicalSize.Papers.A4.Rotated }).Sheet);
        Assert.Null((setup with { Paper = null }).Sheet);
    }

    [Theory]
    [InlineData("margins")]
    [InlineData("columns")]
    [InlineData("resolution")]
    [InlineData("ink")]
    [InlineData("profile")]
    [InlineData("copies")]
    public void A_setup_that_cant_print_is_refused(string broken)
    {
        var good = new PrintSetup(PrintSetupId.New(), "Mine");
        var bad = broken switch
        {
            "margins" => good with { Margins = PageMargins.All(Length.Millimetre(110)) },
            "columns" => good with { Columns = 0 },
            "resolution" => good with { PictureResolution = 10 },
            "ink" => good with { InkLimit = 401 },
            "profile" => good with { Profile = "../elsewhere/x.icc" },
            _ => good with { Copies = _sample.Name.Id },
        };

        Assert.Throws<InvalidEditException>(() => Add(bad));
        Assert.Empty(Project.PrintSetups);
    }

    [Fact]
    public void Deleting_a_field_takes_it_out_of_setups_copies_and_filters()
    {
        var setup = Add(new PrintSetup(PrintSetupId.New(), "Mine")
        {
            Copies = _sample.Cost.Id,
            Only = Condition.Where(Clause.Is(_sample.Type.Id, new ChoiceValue("Unit"))),
        });

        Document.Edit("Delete", t =>
        {
            t.RemoveField(_sample.Cost.Id);
            t.RemoveField(_sample.Type.Id);
            t.FitTemplatesToSchema();
        });

        var after = Project.FindPrintSetup(setup.Id)!;
        Assert.Null(after.Copies);
        Assert.Null(after.Only);
    }

    [Fact]
    public void Deleting_a_set_takes_it_out_of_the_setups_that_print_it()
    {
        var other = CardSet.Create("Promos");
        Document.Edit("Set", t => t.AddSet(other));
        var setup = Add(new PrintSetup(PrintSetupId.New(), "Mine") { Sets = [_sample.Set, other.Id] });

        Document.Edit("Delete set", t => t.RemoveSet(other.Id));

        Assert.Equal([_sample.Set], Project.FindPrintSetup(setup.Id)!.Sets);
    }

    [Fact]
    public void Renaming_a_choice_renames_it_in_setups_filters()
    {
        var empty = new Sample(cards: 0);
        var setup = new PrintSetup(PrintSetupId.New(), "Mine") { Only = Condition.Where(Clause.Is(empty.Type.Id, new ChoiceValue("Unit"))) };
        empty.Document.Edit("Add", t => t.AddPrintSetup(setup));

        empty.Document.Edit("Rename", t =>
        {
            t.UpdateField(empty.Type with { Choices = ["Creature", "Spell"] });
            t.RenameChoicesInRules(empty.Type.Id, c => c == "Unit" ? "Creature" : c);
        });

        Assert.Equal(new ChoiceValue("Creature"), empty.Document.Current.FindPrintSetup(setup.Id)!.Only!.AllOf[0].Values[0]);
    }

    [Fact]
    public void A_template_can_have_another_as_its_back_which_several_fronts_may_share()
    {
        var unit = Template.Create("Unit", PhysicalSize.Cards.Poker);
        var spell = Template.Create("Spell", PhysicalSize.Cards.Poker);
        var back = Template.Create("Back", PhysicalSize.Cards.Poker);
        Document.Edit("Templates", t =>
        {
            t.AddTemplate(back);
            t.AddTemplate(unit with { Back = back.Id });
            t.AddTemplate(spell with { Back = back.Id });
        });

        Assert.Equal(back, Project.BackOf(Project.FindTemplate(unit.Id)!));
        Assert.True(Project.IsBack(back.Id));
        Assert.False(Project.IsBack(unit.Id));

        // Deleting the back leaves its fronts without one.
        Document.Edit("Delete back", t => t.RemoveTemplate(back.Id));
        Assert.All(Project.Templates.Values, t => Assert.Null(t.Back));
    }

    [Theory]
    [InlineData("itself")]
    [InlineData("missing")]
    [InlineData("size")]
    [InlineData("chain")]
    [InlineData("set")]
    public void A_back_that_couldnt_print_is_refused(string broken)
    {
        var front = Template.Create("Front", PhysicalSize.Cards.Poker);
        var back = Template.Create("Back", PhysicalSize.Cards.Poker);
        var third = Template.Create("Third", PhysicalSize.Cards.Poker);
        Document.Edit("Templates", t =>
        {
            t.AddTemplate(front);
            t.AddTemplate(back);
            t.AddTemplate(third);
        });

        void Break(Transaction t)
        {
            switch (broken)
            {
                case "itself":
                    t.UpdateTemplate(front with { Back = front.Id });
                    break;
                case "missing":
                    t.UpdateTemplate(front with { Back = TemplateId.New() });
                    break;
                case "size":
                    t.UpdateTemplate(back with { Size = PhysicalSize.Cards.Tarot });
                    t.UpdateTemplate(front with { Back = back.Id });
                    break;
                case "chain":
                    t.UpdateTemplate(back with { Back = third.Id });
                    t.UpdateTemplate(front with { Back = back.Id });
                    break;
                default:
                    t.UpdateTemplate(front with { Back = back.Id });
                    t.UpdateSet(t.Project.Sets[0] with { Template = back.Id });
                    break;
            }
        }

        Assert.Throws<InvalidEditException>(() => Document.Edit("Break", Break));
        Assert.Null(Project.FindTemplate(front.Id)!.Back);
    }
}
