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
        Assert.True(history.WasOwned(intake, owners.Contains));
        Assert.False(history.WasOwned(remnant, owners.Contains));

        // The next native read may have a different set of recorded owners.
        owners.Clear();
        owners.Add(intake);
        Assert.True(history.Matches(owners.Contains));
        owners.Add(Guid.NewGuid());
        Assert.True(history.Matches(owners.Contains));
        owners.Add(remnant);
        Assert.False(history.Matches(owners.Contains));
        owners.Remove(remnant);
        owners.Remove(intake);
        Assert.False(history.Matches(owners.Contains));
    }
}
