using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Printing;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Services.Snapshots;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

public sealed class PrintSetupCommandsTests
{
    private readonly Sample _s = new();
    private readonly PrintSetupCommands _c;

    public PrintSetupCommandsTests() => _c = new PrintSetupCommands(_s.Document);

    private Project P => _s.Document.Current;

    [Fact]
    public void Copying_a_starting_setup_makes_one_of_the_projects_own_named_after_it_in_one_undo_step()
    {
        var before = P;
        var first = _c.Copy(PrintSetup.Starting[1].Id, "copy");
        var second = _c.Copy(PrintSetup.Starting[1].Id, "copy");

        Assert.Equal(["Home A4 copy", "Home A4 copy 2"], P.PrintSetups.Select(s => s.Name));
        Assert.Equal(PrintSetup.Starting[1] with { Id = first, Name = "Home A4 copy" }, P.FindPrintSetup(first));
        Assert.NotEqual(first, second);
        Assert.Equal(EditLabels.CopyPrintSetup, _s.Document.UndoLabel);
        Assert.True(ChangeSummary.Between(before, P).PrintSetupsChanged);

        _s.Document.Undo();
        Assert.Single(P.PrintSetups);
    }

    [Fact]
    public void A_setting_changes_in_one_undo_step_and_one_the_project_refuses_changes_nothing()
    {
        var id = _c.Copy(PrintSetup.Starting[0].Id, "copy");
        var setup = P.FindPrintSetup(id)!;

        Assert.True(_c.Change(setup with { Columns = 2, Rows = 2 }));
        Assert.Equal((2, 2), (P.FindPrintSetup(id)!.Columns, P.FindPrintSetup(id)!.Rows));
        Assert.Equal(EditLabels.ChangePrintSetup, _s.Document.UndoLabel);

        Assert.False(_c.Change(setup with { Margins = PageMargins.All(Length.Millimetre(200)) }));
        Assert.Equal(2, P.FindPrintSetup(id)!.Columns);
        Assert.Throws<InvalidOperationException>(() => _c.Change(PrintSetup.Starting[0] with { Rows = 1 }));
    }

    [Fact]
    public void A_setup_is_renamed_unless_the_name_is_blank_or_taken()
    {
        var id = _c.Copy(PrintSetup.Starting[2].Id, "copy");

        Assert.True(_c.Rename(id, "  Shop  "));
        Assert.False(_c.Rename(id, " "));
        Assert.False(_c.Rename(id, "home a4"));
        Assert.Equal("Shop", P.FindPrintSetup(id)!.Name);
    }

    [Fact]
    public void A_setup_is_moved_and_deleted()
    {
        var a = _c.Copy(PrintSetup.Starting[0].Id, "copy");
        var b = _c.Copy(PrintSetup.Starting[1].Id, "copy");

        _c.Move(b, 0);
        Assert.Equal([b, a], P.PrintSetups.Select(s => s.Id));

        _c.Delete(b);
        Assert.Equal([a], P.PrintSetups.Select(s => s.Id));
    }
}

public sealed class ProjectProfilesTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string TestProfile(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    [Fact]
    public void A_cmyk_print_profile_is_copied_in_once_and_loads_by_its_name()
    {
        var profiles = new ProjectProfiles(_temp.Path);

        Assert.Equal(AddProfileResult.Added, profiles.Add(TestProfile("hammock-test-cmyk.icc"), out var name));
        Assert.Equal(AddProfileResult.AlreadyThere, profiles.Add(TestProfile("hammock-test-cmyk.icc"), out var again));

        Assert.Equal("hammock-test-cmyk.icc", name);
        Assert.Equal(name, again);
        Assert.Equal([name!], profiles.Names());
        using var loaded = profiles.Load(name!);
        Assert.Equal("Hammock test CMYK", loaded!.Description);
        Assert.Null(profiles.Load("gone.icc"));
    }

    [Fact]
    public void A_file_that_isnt_a_cmyk_print_profile_is_refused_saying_why()
    {
        var profiles = new ProjectProfiles(_temp.Path);
        var text = Path.Combine(_temp.Path, "notes.icc");
        File.WriteAllText(text, "not a profile");

        Assert.Equal(AddProfileResult.NotCmyk, profiles.Add(TestProfile("hammock-test-rgb.icc"), out _));
        Assert.Equal(AddProfileResult.NotAProfile, profiles.Add(text, out var name));
        Assert.Null(name);
        Assert.Empty(profiles.Names());
    }
}
