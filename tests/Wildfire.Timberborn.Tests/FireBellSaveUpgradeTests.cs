using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class FireBellSaveUpgradeTests
{
    private const string Bell = "FireBell.Folktails(Clone)";
    private static readonly TimberbornInventoryDeclaration Site = new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite");
    private static readonly TimberbornInventoryDeclaration Returns = new(TimberbornNativeInventoryRole.BucketReturns, "Wildfire.BucketReturns");
    private static readonly Guid Id = Guid.NewGuid();

    private static TimberbornInitialMaterialBody Body(string spec = Bell, int water = 0, int logs = 10) =>
        new(Id, spec, TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 1)], [],
            [new(Site, false, []), new(Returns, true, [new("Water", water)])], [new("Log", logs)]);

    private static TimberbornOwnedConsequenceSnapshot History(string spec, TimberbornInventoryDeclaration original)
    {
        var body = Body(spec);
        var saved = OwnedNativeDefinitionWitness.Capture(body, [original]);
        var profile = new OwnedBodyAccountingProfile(spec, body.PhysicalBodyKind, TimberbornBurnMaterialKind.Constructed,
            120, 0, 0, [], [], body.BodyProfile, [], body.ConstructionResources!);
        return new([new(Id, saved.Family, OwnedBodyRetention.RetainedBody, profile)], [], [],
            OwnedNativeDefinitionSet.WithInventoryDeclarations([saved]));
    }

    [Fact]
    public void EmptyReturnStoreUpgradesOnlyTheDeclarationAndOnlyOnce()
    {
        var old = History(Bell, Site);
        var current = FireBellSaveUpgrade.Apply(old, [Body()]);
        Assert.Same(old.Owners[0], current.Owners[0]);
        Assert.Single(old.NativeDefinitions!.Get(Id).InventoryDeclarations!);
        var upgraded = current.NativeDefinitions!.Get(Id);
        Assert.True(upgraded.MatchesBody(Body(), [Site, Returns]));
        Assert.False(upgraded.MatchesBody(Body(logs: 9), [Site, Returns]));
        Assert.False(upgraded.MatchesBody(Body(), [Site]));
        Assert.Same(current, FireBellSaveUpgrade.Apply(current, [Body()]));
        Assert.Same(current, FireBellSaveUpgrade.Apply(current, [Body(water: 1)]));
    }

    [Fact]
    public void OtherBuildingsUnexpectedDeclarationsAndUnexplainedWaterAreNotMigrated()
    {
        var old = History(Bell, Site);
        Assert.Same(old, FireBellSaveUpgrade.Apply(old, [Body(water: 1)]));
        var renamed = History(Bell, new(Site.Role, "OtherSite"));
        Assert.Same(renamed, FireBellSaveUpgrade.Apply(renamed, [Body()]));
        const string other = "Other.FireBell.Folktails(Clone)";
        var foreign = History(other, Site);
        Assert.Same(foreign, FireBellSaveUpgrade.Apply(foreign, [Body(other)]));
    }
}
