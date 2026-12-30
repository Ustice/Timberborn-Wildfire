using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialPlanOwnersTests
{
    private static readonly Guid A = new(1, 0, 0, new byte[8]);
    private static readonly Guid B = new(2, 0, 0, new byte[8]);
    private static readonly Guid C = new(3, 0, 0, new byte[8]);

    private readonly TimberbornNativeMaterialRegistry _registry = new(new(3, 1, 1), []);
    private readonly MaterialPlanOwners _plan = new();

    public MaterialPlanOwnersTests()
    {
        _registry.RestoreBindings(new(1, 10, [
            new(A, 9, 2, [new(new(0, 0, 0), 1)]),
            new(B, 1, 2, [new(new(0, 0, 0), 1)]),
            new(C, 2, 2, [new(new(0, 0, 0), 1)])
        ]));
    }

    private void Prepare(Guid[] eligible, Guid[] detached, bool reverse = false)
    {
        Guid[] order = reverse ? [C, B, A] : [A, B, C];
        var owners = order.Select(id => new KeyValuePair<Guid, OwnedBodyRetention>(id,
            id == B ? OwnedBodyRetention.RetiredNativeOwner : OwnedBodyRetention.RetainedBody));
        _plan.Prepare(_registry, _registry.CaptureBindings().Entities, owners, eligible, detached);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PermissionsFollowIdentityAcrossGapsAndDifferentOrders(bool reverse)
    {
        Prepare([A, C], [], reverse);
        Assert.True(_plan.CanActivate(9));
        Assert.False(_plan.CanActivate(1));
        Assert.True(_plan.CanActivate(2));
        Assert.True(_plan.Contribute(9));
        Assert.True(_plan.Contribute(2));
        Assert.True(_plan.Complete);

        _plan.Clear();
        Prepare([C], [A], reverse);
        Assert.False(_plan.CanActivate(9));
        Assert.False(_plan.Contribute(9));
        Assert.True(_plan.CanActivate(2));
        Assert.True(_plan.Contribute(2));
        Assert.True(_plan.Complete);
    }

    private static TimberbornMaterialProjection Pine(Guid entity, int cell) =>
        new(entity, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.Tree("Pine")]);

    [Fact]
    public void SelectionFollowsEachBranchEvenWhenTheSameOwnersStayBound()
    {
        var tree = Pine(A, 0);
        _registry.Reconcile([tree, Pine(C, 0)], []);
        var beside = _registry.Rebuild(_registry.Baseline, [tree, Pine(C, 1)]);
        var scrap = new TimberbornMaterialProjection(C, [new(new(0, 0, 0), 1)],
            [TimberbornMaterialPart.RecoveredStock()]);
        var exposed = _registry.Rebuild(_registry.Baseline, [tree, scrap]);

        foreach (var branch in new[] { _registry, beside, exposed, beside, _registry })
        {
            Prepare([], []);
            _plan.ValidateDesired(branch);
            Assert.True(_plan.Complete);
            Assert.False(_plan.SelectOnce(new(9, 1)));
            // Only the second tree standing alone should already own its slot.
            Assert.Equal(branch != beside, _plan.SelectOnce(new(2, 1)));
            _plan.Clear();
        }
    }

    [Fact]
    public void SharedTreeKeepsItsBindingWhenSiblingPlansAssignTheSameTargetToDifferentArrivals()
    {
        var tree = Pine(A, 0);
        var parent = new TimberbornNativeMaterialRegistry(new(3, 1, 1), []);
        parent.Reconcile([tree], []);
        var left = parent.Rebuild(parent.Baseline, [tree, Pine(B, 1)]);
        var right = parent.Rebuild(parent.Baseline, [tree, Pine(C, 2)]);
        Assert.Equal(left.TargetIdFor(B), right.TargetIdFor(C));
        var trunk = parent.DesiredPages.Single(page => page.ContainsKey(0));

        foreach (var (registry, arrival) in new[] { (left, B), (right, C), (left, B) })
        {
            Assert.Same(trunk, registry.DesiredPages.Single(page => page.ContainsKey(0)));
            var owners = new Dictionary<Guid, OwnedBodyRetention>
            {
                [A] = OwnedBodyRetention.RetainedBody, [arrival] = OwnedBodyRetention.RetainedBody
            };
            var bindings = registry.CaptureBindings().Entities;
            _plan.Prepare(registry, bindings, owners, [arrival], []);
            _plan.ValidateDesired(registry);
            Assert.False(_plan.SelectOnce(new(parent.TargetIdFor(A), 1)));
            Assert.False(_plan.SelectOnce(new(registry.TargetIdFor(arrival), 1)));
            _plan.Clear();

            _plan.Prepare(registry, bindings, owners, [], [A]);
            Assert.Throws<InvalidOperationException>(() => _plan.ValidateDesired(registry));
            _plan.Clear();
        }
    }

    [Fact]
    public void ReusedCellsStillRequirePermissionForHiddenContributors()
    {
        _registry.Reconcile([Pine(A, 0), Pine(C, 0)], []);
        Prepare([A, C], []);
        _plan.ValidateDesired(_registry);
        _plan.Clear();

        Prepare([], [C]);
        Assert.Throws<InvalidOperationException>(() => _plan.ValidateDesired(_registry));
        _plan.Clear();

        Prepare([A], []);
        _plan.ValidateDesired(_registry);
        Assert.True(_plan.Complete);
        Assert.True(_plan.CanActivate(9));
        Assert.False(_plan.CanActivate(2));
    }

    [Fact]
    public void UnorderedRemainderCannotGrantDuplicateRetiredOrDetachedOwnersPermission()
    {
        Assert.Throws<ArgumentException>(() => Prepare([C, A, C], []));
        _plan.Clear();
        Assert.Throws<ArgumentException>(() => Prepare([A, B], []));
        _plan.Clear();
        Assert.Throws<ArgumentException>(() => Prepare([C, B], []));
        _plan.Clear();
        Assert.Throws<ArgumentException>(() => Prepare([C, A], [A]));
        _plan.Clear();
        Assert.Throws<ArgumentException>(() => Prepare([A, Guid.Empty], []));
    }
}
