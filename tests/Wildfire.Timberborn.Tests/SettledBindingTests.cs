using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider;

namespace Wildfire.Timberborn.Tests;

public sealed class SettledBindingTests
{
    [Fact]
    public void OnlyPreviouslyOwnedLeftoversCanUseTheHarvestedTreeCheck()
    {
        const BindingMatch stump = BindingMatch.HarvestedTree;
        const TimberbornInitialCaptureExclusion leftover = TimberbornInitialCaptureExclusion.TreeLeftover;
        Assert.Equal(stump, AdmittedBinding(stump, leftover, false));
        Assert.Equal(BindingMatch.None, AdmittedBinding(stump, leftover, true));
        Assert.Equal(BindingMatch.None, AdmittedBinding(stump, null, false));
        Assert.Equal(BindingMatch.None, AdmittedBinding(stump, TimberbornInitialCaptureExclusion.EmptyTreeRemnant, false));
        Assert.Equal(BindingMatch.None, AdmittedBinding(BindingMatch.StandingTree, leftover, false));
        Assert.Equal(BindingMatch.StandingTree, AdmittedBinding(BindingMatch.StandingTree, null, false));
    }

    [Fact]
    public void ACheckedStumpStillNeedsCurrentLifecycleAndStackReadings()
    {
        var roles = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var checks = new BindingChecks([true, false, true],
            [BindingMatch.HarvestedTree, BindingMatch.HarvestedTree, BindingMatch.None], default, new([roles]));
        Assert.Equal(BindingMatch.HarvestedTree, checks.Accepted(0));
        Assert.Equal(BindingMatch.None, checks.Accepted(1));
        Assert.Equal(BindingMatch.None, checks.Accepted(2));
        Assert.Equal(BindingMatch.HarvestedTree, checks.RebuiltLifecycle(0, roles));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(1, roles));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(2, roles));

        var rebuild = checks with { RetainedDeclarations = null };
        Assert.Equal(BindingMatch.HarvestedTree, rebuild.RebuiltLifecycle(0, roles));
        Assert.Equal(BindingMatch.HarvestedTree, checks.RebuiltLifecycle(0, new(roles.EntityId, [])));
    }

    [Fact]
    public void RebuildingRequiresBothStumpChecksAndRecordsOwnershipForTheNextWalk()
    {
        var tree = Guid.NewGuid();
        var history = new NativeAdmissionHistory([tree]);
        var checks = new BindingChecks([true, false, true, true],
            [BindingMatch.HarvestedTree, BindingMatch.HarvestedTree, BindingMatch.None, BindingMatch.StandingTree],
            default, null);

        Assert.False(checks.CanReadmitStump(1, tree, history));
        Assert.False(checks.CanReadmitStump(2, tree, history));
        Assert.False(checks.CanReadmitStump(3, tree, history));
        Assert.False(checks.CanReadmitStump(0, tree, new NativeAdmissionHistory([])));
        Assert.True(checks.CanReadmitStump(0, tree, history));
        Assert.True(history.Matches([tree, Guid.NewGuid()]));
        Assert.False(history.Matches([]));
    }

    [Fact]
    public void LateRebuildKeepsTheOwnerCheckButRereadsGrowthForReplacedDeclarations()
    {
        var original = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var refreshed = new TimberbornBodyInventoryDeclarations(original.EntityId, []);
        var retained = new TimberbornInventoryDeclarationCapture([original]);
        var checks = new BindingChecks([true], [BindingMatch.StandingTree], default, retained);

        Assert.Same(original, checks.DeclarationsAt(0, refreshed));
        Assert.Equal(BindingMatch.StandingTree, checks.RebuiltLifecycle(0, original));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(0, refreshed));
        Assert.Equal(BindingMatch.StandingTree, checks.Accepted(0));
    }

    [Fact]
    public void RebuildingMembershipUsesTheBodyDeclarationsAndRequiresBothReaders()
    {
        var current = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var checks = new BindingChecks([true, false, true, true, true],
            [BindingMatch.StandingCrop, BindingMatch.StandingTree, BindingMatch.None, BindingMatch.Plant, BindingMatch.Simple],
            default, null);

        Assert.Equal(BindingMatch.StandingCrop, checks.Accepted(0));
        Assert.Equal(BindingMatch.None, checks.Accepted(1));
        Assert.Equal(BindingMatch.None, checks.Accepted(2));
        Assert.Equal(BindingMatch.Plant, checks.Accepted(3));
        Assert.Equal(BindingMatch.Simple, checks.Accepted(4));

        Assert.Same(current, checks.DeclarationsAt(0, current));
        Assert.Equal(BindingMatch.StandingCrop, checks.RebuiltLifecycle(0, current));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(1, current));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(2, current));
        Assert.Equal(BindingMatch.Plant, checks.RebuiltLifecycle(3, current));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(4, current));
    }
}
