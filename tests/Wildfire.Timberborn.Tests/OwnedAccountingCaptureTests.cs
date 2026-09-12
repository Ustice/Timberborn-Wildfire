using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedAccountingCaptureTests
{
    [Fact]
    public void AccountingProfileReusePreservesDamageAndDetectsChangedDefinitionValues()
    {
        var key = new TimberbornBurnDamageTargetKey("tree:fixture");
        var grid = new FireGrid(1, 1, 1);
        var descriptor = new TimberbornBurnDamageDescriptor("Pine", TimberbornBurnDamageTargetKind.Tree,
            TimberbornBurnMaterialKind.Wood, [new("Log", 2)], [], TimberbornBurnableCatalog.Default.Lookup("Pine"));
        var service = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([]));
        service.RegisterTargets(grid, [new(key, "Pine", [new(0, 0, 0)], descriptorOverride: descriptor)]);
        var first = service.CaptureOwnedProfile(key);
        Assert.Same(first, service.CaptureOwnedProfile(key));
        service.RestoreState([service.CaptureState().Single() with { DamageTaken = 1, LastDamagedTick = 7 }]);
        Assert.Same(first, service.CaptureOwnedProfile(key));
        var damage = TimberbornWildfirePersistenceCodec.CaptureConsequences(service);
        Assert.Equal(new TimberbornBurnDamagePersistenceEntry(key.StableId, 1, 7), damage.BurnDamageStates.Single());
        ((TimberbornBurnDamageResourceStack[])descriptor.ResourceYields)[0] = new("Log", 3);
        var changed = service.CaptureOwnedProfile(key);
        Assert.Equal(2, first.ResourceYields.Single().Amount);
        Assert.Equal(3, changed.ResourceYields.Single().Amount);
        Assert.Same(changed, service.CaptureOwnedProfile(key));
        Assert.True(service.RemoveTarget(key));
        Assert.Throws<KeyNotFoundException>(() => service.CaptureOwnedProfile(key));
        Assert.Empty(TimberbornWildfirePersistenceCodec.CaptureConsequences(service).BurnDamageStates);
        Assert.Equal(1, damage.BurnDamageStates.Single().DamageTaken);
    }
}
