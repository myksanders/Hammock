using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Art;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests.Art;

public sealed class ArtLinksTests : IDisposable
{
    private static readonly FieldId ArtField = FieldId.New();
    private static readonly FieldId SetField = FieldId.New();
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Folder => _temp.Sub("art");

    private string File(string name)
    {
        var path = Path.Combine([Folder, .. name.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, "pixels");
        return Path.GetFullPath(path);
    }

    private ArtSource Source(params TextPart[] pattern) => new(Folder, [.. pattern]);

    private static Card CardWith(string? art, string? set = null)
    {
        var card = Card.Create(default);
        card = art is null ? card : card.With(ArtField, new TextValue(art));
        return set is null ? card : card.With(SetField, new TextValue(set));
    }

    private static ArtLocation Locate(ArtSource source, Card card) => ArtLinks.Locate(source, card, ValueFormatters.Plain);

    [Fact]
    public void The_pattern_finds_each_cards_file_in_the_art_folder()
    {
        var path = File("Goblin.png");

        var found = Locate(Source(new FieldText(ArtField), new LiteralText(".png")), CardWith("Goblin"));

        Assert.True(found.Found);
        Assert.Equal(path, found.Path);
        Assert.Equal(ArtLinkKind.Pattern, found.Kind);
        Assert.Equal("Goblin.png", found.Name);
    }

    [Fact]
    public void A_pattern_may_lead_into_subfolders()
    {
        var path = File("Core/Goblin.tif");

        var found = Locate(Source(new FieldText(SetField), new LiteralText("/"), new FieldText(ArtField), new LiteralText(".tif")), CardWith("Goblin", "Core"));

        Assert.Equal(path, found.Path);
    }

    [Fact]
    public void Without_an_extension_the_first_kind_of_picture_there_is_found()
    {
        File("Goblin.psd");
        var tif = File("Goblin.tif");

        var found = Locate(Source(new FieldText(ArtField)), CardWith("Goblin"));

        Assert.Equal(tif, found.Path); // .tif comes before .psd
        Assert.Equal("Goblin.tif", found.Name);
    }

    [Fact]
    public void A_missing_file_an_empty_field_and_no_folder_each_say_why()
    {
        var source = Source(new FieldText(ArtField), new LiteralText(".png"));

        Assert.Equal(ArtProblem.NotFound, Locate(source, CardWith("Nobody")).Problem);
        Assert.Equal("Nobody.png", Locate(source, CardWith("Nobody")).Name);
        var empty = Locate(source, CardWith(null));
        Assert.Equal((ArtProblem.EmptyField, ArtField), (empty.Problem, empty.EmptyField));
        Assert.False(empty.HasLink);
        Assert.Equal(ArtProblem.NoFolder, Locate(source with { Folder = null }, CardWith("Goblin")).Problem);
        Assert.Equal(ArtProblem.NoPattern, Locate(new ArtSource(Folder, []), CardWith("Goblin")).Problem);
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("a:b")]
    public void A_name_that_would_leave_the_folder_is_refused(string value)
    {
        File("secret.png");

        var found = Locate(Source(new FieldText(ArtField), new LiteralText(".png")), CardWith(value));

        Assert.Equal(ArtProblem.UnusableName, found.Problem);
        Assert.Null(found.Path);
    }

    [Fact]
    public void A_file_linked_by_hand_wins_over_the_pattern()
    {
        File("Goblin.png");
        var promo = File("promos/Goblin foil.png");
        var card = CardWith("Goblin").WithArt(new CardArt(ArtLinks.LinkTo(Source(), promo)));

        var found = Locate(Source(new FieldText(ArtField), new LiteralText(".png")), card);

        Assert.Equal((ArtLinkKind.ByHand, promo), (found.Kind, found.Path));
    }

    [Fact]
    public void A_file_inside_the_folder_is_linked_relative_to_it_so_it_follows_the_folder()
    {
        var promo = File("promos/foil.png");

        var link = ArtLinks.LinkTo(Source(), promo);
        Assert.Equal(new ArtFile("promos/foil.png", InArtFolder: true), link);

        // The art moves: choosing the new folder relinks the card.
        var moved = _temp.Sub("moved");
        Directory.Move(Folder, moved);
        var card = Card.Create(default).WithArt(new CardArt(link));
        Assert.Equal(ArtProblem.NotFound, Locate(Source(), card).Problem);
        Assert.Equal(Path.Combine(moved, "promos", "foil.png"), Locate(new ArtSource(moved, []), card).Path);
    }

    [Fact]
    public void A_file_outside_the_folder_is_linked_by_its_full_path()
    {
        var elsewhere = _temp.Sub("elsewhere.png");
        System.IO.File.WriteAllText(elsewhere, "pixels");

        var link = ArtLinks.LinkTo(Source(), elsewhere);

        Assert.Equal(new ArtFile(Path.GetFullPath(elsewhere), InArtFolder: false), link);
        Assert.True(Locate(new ArtSource(null, []), Card.Create(default).WithArt(new CardArt(link))).Found);
    }

    [Fact]
    public void The_report_tells_found_changed_missing_and_unlinked_art_apart()
    {
        var goblin = File("Goblin.png");
        var source = Source(new FieldText(ArtField), new LiteralText(".png"));
        var seen = new ArtSeen(_temp.Sub("project"));

        Assert.Equal(ArtStatus.Found, ArtReport.Check(source, CardWith("Goblin"), ValueFormatters.Plain, seen).Status);
        Assert.Equal(ArtStatus.Missing, ArtReport.Check(source, CardWith("Orc"), ValueFormatters.Plain, seen).Status);
        Assert.Equal(ArtStatus.NoArt, ArtReport.Check(source, CardWith(null), ValueFormatters.Plain, seen).Status);

        System.IO.File.WriteAllText(goblin, "new pixels");
        Assert.Equal(ArtStatus.Changed, ArtReport.Check(source, CardWith("Goblin"), ValueFormatters.Plain, seen).Status);

        seen.Accept([goblin]);
        Assert.Equal(ArtStatus.Found, ArtReport.Check(source, CardWith("Goblin"), ValueFormatters.Plain, seen).Status);
    }

    [Fact]
    public void What_was_seen_is_remembered_by_the_project_on_this_computer()
    {
        var goblin = File("Goblin.png");
        var first = new ArtSeen(_temp.Sub("project"));
        Assert.False(first.HasChanged(goblin));
        first.Save();

        System.IO.File.WriteAllText(goblin, "redrawn");
        System.IO.File.SetLastWriteTimeUtc(goblin, DateTime.UtcNow.AddMinutes(1));

        Assert.True(new ArtSeen(_temp.Sub("project")).HasChanged(goblin));
        Assert.True(System.IO.File.Exists(Path.Combine(_temp.Sub("project"), ".hammock", ArtSeen.FileName)));
    }
}
