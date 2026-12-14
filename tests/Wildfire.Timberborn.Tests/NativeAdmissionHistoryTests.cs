using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAdmissionHistoryTests
{
    [Fact]
    public void UnrelatedOwnersCanChangeButBothAdmissionDecisionsMustStillMatch()
    {
        var history = new NativeAdmissionHistory();
        var intake = Guid.NewGuid();
        var remnant = Guid.NewGuid();
        var owners = new HashSet<Guid> { intake, Guid.NewGuid() };
        Assert.True(history.WasOwned(intake, owners));
        Assert.False(history.WasOwned(remnant, owners));

        // The provider reuses the same lookup for the next native read.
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
