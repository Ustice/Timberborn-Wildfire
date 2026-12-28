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
