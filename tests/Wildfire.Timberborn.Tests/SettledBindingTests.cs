using Wildfire.Timberborn.Mapping;
using static Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider;

namespace Wildfire.Timberborn.Tests;

public sealed class SettledBindingTests
{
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
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(3, current));
        Assert.Equal(BindingMatch.None, checks.RebuiltLifecycle(4, current));
    }
}
