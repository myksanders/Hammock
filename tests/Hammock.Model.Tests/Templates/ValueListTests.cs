namespace Hammock.Model.Tests.Templates;

public sealed class ValueListTests
{
    [Fact]
    public void Lists_with_the_same_items_are_equal_and_hash_alike()
    {
        ValueList<int> a = [1, 2, 3];
        ValueList<int> b = [1, 2, 3];

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, [3, 2, 1]);
    }

    [Fact]
    public void The_default_list_is_empty_and_equal_to_an_empty_one()
    {
        ValueList<int> none = default;

        Assert.True(none.IsEmpty);
        Assert.Equal(none, []);
        Assert.Equal([5], none.Add(5));
    }

    [Fact]
    public void Records_holding_lists_compare_by_content()
    {
        Assert.Equal(new Holder([1, 2]), new Holder([1, 2]));
        Assert.NotEqual(new Holder([1, 2]), new Holder([1]));
    }

    [Fact]
    public void Changes_return_new_lists_and_leave_the_original_alone()
    {
        ValueList<string> list = ["a", "b"];

        Assert.Equal(["a", "x", "b"], list.Insert(1, "x"));
        Assert.Equal(["a", "c"], list.SetItem(1, "c"));
        Assert.Equal(["b"], list.RemoveAt(0));
        Assert.Equal(1, list.FindIndex(s => s == "b"));
        Assert.Equal(["a", "b"], list);
    }

    private sealed record Holder(ValueList<int> Items);
}
