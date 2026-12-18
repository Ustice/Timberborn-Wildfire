using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialPagesTests
{
    private readonly record struct Key(int Id)
    {
        public override int GetHashCode() => Id % 2 == 0 ? int.MinValue : -1;
    }

    [Fact]
    public void CollidingKeysRemainIndependentAcrossSiblingPlans()
    {
        var first = new MaterialPages<Key, string> { [new(0)] = "a", [new(2)] = "b", [new(1)] = "c" };
        Assert.Throws<InvalidOperationException>(() => new MaterialPages<Key, string>(first));
        first.Publish();
        var left = new MaterialPages<Key, string>(first);
        var right = new MaterialPages<Key, string>(first);
        left[new(0)] = "left";
        Assert.True(left.Remove(new(2), out var old));
        Assert.Equal("b", old);
        left.Add(new(4), "d");
        right[new(2)] = "right";
        Assert.False(right.TryAdd(new(0), "duplicate"));
        left.Publish();
        right.Publish();

        Assert.Equal("a", first[new(0)]);
        Assert.Equal("b", first[new(2)]);
        Assert.Equal("a", right[new(0)]);
        Assert.Equal("right", right[new(2)]);
        Assert.Equal("left", left[new(0)]);
        Assert.False(left.ContainsKey(new(2)));
        Assert.False(first.ContainsKey(new(4)));
        Assert.Equal("d", left[new(4)]);
        Assert.Equal(3, left.Count);
        Assert.Equal(3, right.Count);
        Assert.Equal([0, 4], left.Unshared(first).Select(pair => pair.Key.Id).Order());
        Assert.Equal([0, 2], first.Unshared(left).Select(pair => pair.Key.Id).Order());
        Assert.Empty(left.Unshared(left));
        Assert.Throws<InvalidOperationException>(() => left[new(0)] = "late");
        Assert.Throws<InvalidOperationException>(() => first.Remove(new(0), out _));
    }
}
