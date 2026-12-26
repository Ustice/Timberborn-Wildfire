using Timberborn.Common;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class ComponentIdentityTests
{
    private sealed record Component(int Number);

    [Fact]
    public void RepeatedLookupsKeepDistinctComponentsEvenWhenTheyCompareEqual()
    {
        var first = new Component(1);
        var second = new Component(1);
        Component[] hits = [first, second, first, second];
        var unique = hits.Distinct(NativeReference<Component>.Instance);
        Assert.Collection(unique, item => Assert.Same(first, item), item => Assert.Same(second, item));
    }

    [Fact]
    public void ARevisionAloneRejectsAReplacementEvenIfTheSameItemComesBack()
    {
        var item = new object();
        var components = new List<object> { item };
        var view = components.AsReadOnlyList();
        var first = NativeListSnapshot<object>.Revision(view);
        Assert.False(default(NativeListSnapshot<object>.Stamp).Matches(default));
        if (!first.Available) return; // Unknown runtimes always repeat the component lookup.
        Assert.True(first.Matches(NativeListSnapshot<object>.Revision(view)));
        Assert.False(first.Matches(NativeListSnapshot<object>.Revision(new List<object> { item }.AsReadOnlyList())));
        components[0] = new object();
        components[0] = item;
        Assert.False(first.Matches(NativeListSnapshot<object>.Revision(view)));
    }

    [Fact]
    public void MembershipRequiresTheSameReferencesInTheSameOrder()
    {
        var first = new Component(1);
        var second = new Component(2);
        var components = new List<object> { first, second };
        var current = components.AsReadOnlyList();
        var captured = new NativeListSnapshot<object>(current);
        Assert.True(captured.Matches(current));
        components[0] = new Component(1);
        Assert.False(captured.Matches(current));
        components[0] = first;
        components.Reverse();
        Assert.False(captured.Matches(current));
        components.Reverse();
        components.Add(second);
        Assert.False(captured.Matches(current));
        components.RemoveRange(1, 2);
        Assert.False(captured.Matches(current));
        components.Add(second);
        Assert.True(captured.Matches(current));
    }

    [Fact]
    public void PartialWalkStopsBeforeAReplacementReorderingOrRemoval()
    {
        var first = new Component(1);
        var second = new Component(1);
        var items = new List<Component> { first, second };
        var view = items.AsReadOnlyList();
        var snapshot = new NativeListSnapshot<Component>(view);
        Assert.Equal(2, snapshot.CommonPrefixLength(view));
        items.Add(new Component(2));
        Assert.Equal(2, snapshot.CommonPrefixLength(view));
        Assert.False(snapshot.Matches(view));
        items[1] = new Component(1);
        Assert.Equal(1, snapshot.CommonPrefixLength(view));
        items[1] = second;
        items.RemoveRange(1, 2);
        Assert.Equal(1, snapshot.CommonPrefixLength(view));
        items.Add(second);
        items.Reverse(0, 2);
        Assert.Equal(0, snapshot.CommonPrefixLength(view));
        items.RemoveRange(0, 2);
        Assert.Equal(0, snapshot.CommonPrefixLength(view));
    }

    [Fact]
    public void EqualButReorderedObjectsAreDetectedAcrossRepeatedCaptures()
    {
        var items = Enumerable.Range(0, 64).Select(_ => new Component(1)).ToList();
        for (int i = 0; i < items.Count; i++)
        {
            var view = items.AsReadOnlyList();
            var snapshot = new NativeListSnapshot<Component>(view);
            Assert.True(snapshot.Matches(view));
            var previous = items[i];
            items.RemoveAt(i);
            items.Insert(i, new Component(1));
            Assert.False(snapshot.Matches(view));
            items[i] = previous;
            Assert.True(snapshot.Matches(view));
            items.Reverse();
            Assert.False(snapshot.Matches(view));
        }
    }

    [Fact]
    public void EqualVersionsOnDifferentSourcesCannotHideAReplacement()
    {
        object first = new Component(1);
        var original = new List<object> { first, new Component(2) };
        var snapshot = new NativeListSnapshot<object>(original.AsReadOnlyList());
        var other = new List<object> { first, new Component(2) };
        Assert.False(snapshot.Matches(other.AsReadOnlyList()));
        Assert.True(snapshot.Matches(original.ToList().AsReadOnlyList()));
        original.RemoveAt(1);
        original.Add(new Component(2));
        Assert.False(snapshot.Matches(original.AsReadOnlyList()));
    }
}
