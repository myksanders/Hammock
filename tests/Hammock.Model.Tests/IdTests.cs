namespace Hammock.Model.Tests;

public sealed class IdTests
{
    [Fact]
    public void New_ids_always_sort_in_creation_order()
    {
        var ids = Enumerable.Range(0, 100_000).Select(_ => CardId.New()).ToList();

        Assert.Equal(ids, ids.Order());
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void New_ids_are_version_7()
    {
        Assert.Equal(7, CardId.New().Value.Version);
        Assert.Equal(7, FieldId.New().Value.Version);
    }

    [Fact]
    public void Ids_round_trip_through_text()
    {
        var id = CardId.New();

        Assert.Equal(id, CardId.Parse(id.ToString()));
        Assert.Equal(32, id.ToString().Length);
    }
}
