using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAdmissionHistoryTests
{
    [Fact]
    public void UnrelatedOwnersCanChangeButBothAdmissionDecisionsMustStillMatch()
    {
        var intake = Guid.NewGuid();
        var remnant = Guid.NewGuid();
        var owners = new List<Guid> { intake, Guid.NewGuid() };
        var history = new NativeAdmissionHistory(owners);
        Assert.True(history.WasOwned(intake));
        Assert.False(history.WasOwned(remnant));

        // The next native read may have a different set of recorded owners.
        owners.Clear();
        owners.Add(intake);
        Assert.True(history.Matches(owners));
        owners.Add(Guid.NewGuid());
        Assert.True(history.Matches(owners));
        owners.Add(remnant);
        Assert.False(history.Matches(owners));
        owners.Remove(remnant);
        owners.Remove(intake);
        Assert.False(history.Matches(owners));
    }
}
