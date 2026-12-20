using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Art;
using Hammock.Services.Editing;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests.Art;

public sealed class ArtCommandsTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Sample _s = new();
    private readonly ArtCommands _art;

    public ArtCommandsTests() => _art = new ArtCommands(_s.Document);

    public void Dispose() => _temp.Dispose();

    private Card Card(int i) => _s.Document.Current.Cards[_s.CardIds[i]];

    [Fact]
    public void Choosing_the_folder_and_the_pattern_are_undoable_steps()
    {
        _art.SetFolder(_temp.Path);
        _art.SetPattern([new FieldText(_s.Name.Id), new LiteralText(".png")]);

        Assert.Equal(Path.GetFullPath(_temp.Path), _s.Document.Current.Art.Folder);
        Assert.Equal(EditLabels.ArtPattern, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.True(_s.Document.Current.Art.Pattern.IsEmpty);
        Assert.Equal(EditLabels.ArtFolder, _s.Document.UndoLabel);
    }

    [Fact]
    public void Setting_what_is_already_set_makes_no_step()
    {
        _art.SetFolder(_temp.Path);
        var undo = _s.Document.UndoCount;

        _art.SetFolder(_temp.Path);
        _art.SetPattern([]);
        _art.UsePattern([Card(0).Id]);

        Assert.Equal(undo, _s.Document.UndoCount);
    }

    [Fact]
    public void Linking_by_hand_resets_the_placement_and_using_the_pattern_drops_both()
    {
        _art.SetFolder(_temp.Path);
        var id = Card(0).Id;
        _art.Place(id, new ArtCrop(LengthPoint.Mm(1, 1), 2));

        _art.LinkByHand([id], Path.Combine(_temp.Path, "promo.png"));
        Assert.Equal(new CardArt(new ArtFile("promo.png", InArtFolder: true)), Card(0).Art);

        _art.Place(id, new ArtCrop(LengthPoint.Mm(1, 1), 2));
        _art.UsePattern([id]);
        Assert.Null(Card(0).Art);
    }

    [Fact]
    public void Resetting_the_placement_keeps_the_link()
    {
        var id = Card(1).Id;
        var outside = Path.Combine(_temp.Path, "x.png");
        _art.LinkByHand([id], outside);
        _art.Place(id, new ArtCrop(default, 0.5));

        _art.ResetPlacement([id]);

        Assert.Equal(new CardArt(new ArtFile(Path.GetFullPath(outside), InArtFolder: false)), Card(1).Art);
        Assert.Equal(EditLabels.ResetArtPlacement, _s.Document.UndoLabel);
    }
}
