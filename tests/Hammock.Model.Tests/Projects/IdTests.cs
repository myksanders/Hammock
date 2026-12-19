using Hammock.Model.Projects;

namespace Hammock.Model.Tests.Projects;

public sealed class IdTests
{
    [Fact]
    public void New_ids_sort_in_the_order_they_were_made()
    {
        // Thousands per millisecond, as when an import creates many cards at once.
        var ids = Enumerable.Range(0, 10_000).Select(_ => CardId.New()).ToList();

        Assert.Equal(ids, ids.Order());
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void New_ids_are_version_7_uuids()
    {
        Assert.Equal(7, CardId.New().Value.Version);
        Assert.Equal(7, FieldId.New().Value.Version);
        Assert.Equal(7, SetId.New().Value.Version);
    }
}
