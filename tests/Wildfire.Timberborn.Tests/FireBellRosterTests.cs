using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class FireBellRosterTests
{
    [Fact]
    public void ReusesMembershipUntilARealChangeAndPreservesInFlightEnumeration()
    {
        var members = new FireBellRoster.Members<object>();
        var id = Guid.NewGuid();
        var station = new object();
        members.Register(id, station);
        var live = members.Snapshot;
        members.Register(id, station);
        Assert.Same(live, members.Snapshot);
        members.Remove(id, station);
        Assert.Empty(members.Snapshot);
        Assert.Same(station, Assert.Single(live));
    }

    [Fact]
    public void ADelayedExitCannotRemoveTheReplacement()
    {
        var members = new FireBellRoster.Members<object>();
        var id = Guid.NewGuid();
        var old = new object();
        var replacement = new object();
        members.Register(id, old);
        members.Register(id, replacement);
        var current = members.Snapshot;
        members.Remove(id, old);
        Assert.Same(current, members.Snapshot);
        Assert.Same(replacement, Assert.Single(current));
        members.Clear();
        Assert.Empty(members.Snapshot);
    }
}
