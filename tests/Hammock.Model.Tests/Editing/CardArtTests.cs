using System.Collections.Immutable;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Model.Tests.Editing;

public sealed class CardArtTests
{
    private readonly Sample _s = new();

    private Card First => _s.Document.Current.Cards[_s.CardIds[0]];

    private static readonly ArtCrop Crop = new(LengthPoint.Mm(-2, 1), 1.5);

    [Fact]
    public void Cards_with_different_art_are_different_and_empty_art_is_none()
    {
        var card = Card.Create(default);

        Assert.NotEqual(card, card.WithArt(new CardArt(Crop: Crop)));
        Assert.Equal(card.WithArt(new CardArt(Crop: Crop)), card.WithArt(new CardArt(Crop: Crop)));
        Assert.Null(card.WithArt(new CardArt()).Art);
        Assert.Same(card, card.WithArt(null));
    }

    [Fact]
    public void Setting_the_art_source_is_one_undoable_change_that_says_so()
    {
        ChangeSet? seen = null;
        _s.Document.Changed += (_, c) => seen = c;
        var source = new ArtSource("/art", [new FieldText(_s.Name.Id), new LiteralText(".png")]);

        _s.Document.Edit("Art", t => t.SetArtSource(source));

        Assert.Equal(source, _s.Document.Current.Art);
        Assert.True(seen?.ArtSourceChanged);
        _s.Document.Undo();
        Assert.True(_s.Document.Current.Art.IsNone);
    }

    [Fact]
    public void A_pattern_naming_a_missing_field_is_refused()
    {
        var source = new ArtSource("/art", [new FieldText(FieldId.New())]);

        Assert.Throws<InvalidEditException>(() => _s.Document.Edit("Art", t => t.SetArtSource(source)));
    }

    [Fact]
    public void Deleting_a_field_the_pattern_uses_is_refused()
    {
        _s.Document.Edit("Art", t => t.SetArtSource(new ArtSource(null, [new FieldText(_s.Rules.Id)])));

        Assert.Throws<InvalidEditException>(() => _s.Document.Edit("Delete", t => t.RemoveField(_s.Rules.Id)));
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("a//b.png")]
    [InlineData(@"a\b.png")]
    [InlineData("C:/art.png")]
    [InlineData("")]
    public void A_link_inside_the_art_folder_must_stay_inside_it(string name)
    {
        Assert.Throws<InvalidEditException>(() =>
            _s.Document.Edit("Link", t => t.UpdateCard(First.WithArt(new CardArt(new ArtFile(name, InArtFolder: true))))));
    }

    [Fact]
    public void A_link_elsewhere_is_any_path_and_a_crop_needs_a_positive_scale()
    {
        _s.Document.Edit("Link", t => t.UpdateCard(First.WithArt(new CardArt(new ArtFile(@"D:\Art\x.png", InArtFolder: false)))));

        Assert.Throws<InvalidEditException>(() =>
            _s.Document.Edit("Crop", t => t.UpdateCard(First.WithArt(new CardArt(Crop: Crop with { Scale = 0 })))));
    }

    [Fact]
    public void A_card_whose_art_changed_counts_as_changed()
    {
        ChangeSet? seen = null;
        _s.Document.Changed += (_, c) => seen = c;

        _s.Document.Edit("Crop", t => t.UpdateCard(First.WithArt(new CardArt(Crop: Crop))));

        Assert.Equal(ImmutableArray.Create(First.Id), seen!.Cards.Changed);
    }
}
