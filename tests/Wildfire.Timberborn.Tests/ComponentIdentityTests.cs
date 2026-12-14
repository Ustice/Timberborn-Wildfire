using Timberborn.Common;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class ComponentIdentityTests
{
    private sealed record Component(int Number);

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
