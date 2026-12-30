using Wildfire.Core;
using Wildfire.Timberborn.Ignition;

namespace Wildfire.Timberborn.Tests;

public sealed class NaturalIgnitionRegistryTests : IClassFixture<NativeRuntimeContracts<NaturalIgnitionRegistryTests>>
{
    private readonly NativeRuntimeContracts<NaturalIgnitionRegistryTests> _native;

    public NaturalIgnitionRegistryTests(NativeRuntimeContracts<NaturalIgnitionRegistryTests> native) => _native = native;

    [Fact]
    public void ReplantingDuringTheWorkshopPassWaitsForTheNextOpportunity() => _native.Run(nameof(Replant));

    [Fact]
    public void HarvestDuringAPlantWindowSkipsOnlyTheOldOwner() => _native.Run(nameof(Harvest));

    [Fact]
    public void LateDeletionCannotRemoveTheReplacementFromEitherSearch() => _native.Run(nameof(LateDelete));

    private static void Replant()
    {
        var registry = new NaturalIgnitionRegistry();
        var shop = Register(registry, 1, NaturalIgnitionKind.FireUsingBuilding);
        var tree = Register(registry, 2);
        using var sample = registry.Observe(1).GetEnumerator();
        Assert.True(sample.MoveNext());
        Assert.Same(shop, sample.Current);
        registry.Remove(tree);
        var replacement = Register(registry, 2);
        Assert.False(sample.MoveNext());
        Assert.Same(replacement, registry.Observe(2).Last());
    }

    private static void Harvest()
    {
        var registry = new NaturalIgnitionRegistry();
        var first = Register(registry, 1);
        var harvested = Register(registry, 2);
        var last = Register(registry, 3);
        using var sample = registry.Observe(1).GetEnumerator();
        Assert.True(sample.MoveNext());
        Assert.Same(first, sample.Current);
        registry.Remove(harvested);
        Assert.True(sample.MoveNext());
        Assert.Same(last, sample.Current);
        Assert.False(sample.MoveNext());
    }

    private static void LateDelete()
    {
        var registry = new NaturalIgnitionRegistry();
        var tree = Register(registry, 1);
        registry.Remove(tree);
        var replacement = Register(registry, 1);
        registry.Remove(tree);
        Assert.Same(replacement, Assert.Single(registry.Observe(2)));
        Assert.Same(replacement, Assert.Single(registry.Review(NaturalIgnitionKind.DeadVegetation, Guid.Empty)));
    }

    private static NaturalIgnitionSource Register(NaturalIgnitionRegistry registry, int id,
        NaturalIgnitionKind kind = NaturalIgnitionKind.DeadVegetation)
    {
        var source = new NaturalIgnitionSource(registry);
        typeof(NaturalIgnitionSource).GetProperty(nameof(source.Id), NativeSoilFixture.Flags)!
            .SetValue(source, new Guid(id, 0, 0, new byte[8]));
        typeof(NaturalIgnitionSource).GetProperty(nameof(source.Kind), NativeSoilFixture.Flags)!.SetValue(source, kind);
        registry.Add(source);
        return source;
    }
}
