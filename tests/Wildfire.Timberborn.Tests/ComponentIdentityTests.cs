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
        object[] components = [first, second];
        Assert.True(ComponentIdentity.Same(components, new List<Component> { first, second }));
        Assert.False(ComponentIdentity.Same(components, new object[] { new Component(1), second }));
        Assert.False(ComponentIdentity.Same(components, new object[] { second, first }));
        Assert.False(ComponentIdentity.Same(components, new object[] { first }));
        Assert.False(ComponentIdentity.Same(components, new object[] { first, second, second }));
    }
}
