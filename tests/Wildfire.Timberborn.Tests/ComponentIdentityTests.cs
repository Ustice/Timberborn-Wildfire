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
        object[] captured = [first, second];
        var components = new List<object> { first, second };
        var current = components.AsReadOnlyList();
        Assert.True(ComponentIdentity.Same(captured, current));
        components[0] = new Component(1);
        Assert.False(ComponentIdentity.Same(captured, current));
        components[0] = first;
        components.Reverse();
        Assert.False(ComponentIdentity.Same(captured, current));
        components.Reverse();
        components.Add(second);
        Assert.False(ComponentIdentity.Same(captured, current));
        components.RemoveRange(1, 2);
        Assert.False(ComponentIdentity.Same(captured, current));
        components.Add(second);
        Assert.True(ComponentIdentity.Same(captured, current));
    }
}
