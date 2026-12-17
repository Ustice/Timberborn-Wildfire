using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeTargetIndexTests
{
    private static readonly FireGrid Grid = new(12, 12, 4);
    private static readonly Guid TreeId = Guid.Parse("00000000-0000-0000-0000-000000000011");

    [Theory]
    [InlineData(1u)]
    [InlineData(uint.MaxValue - 1)]
    public void SparseRestoresKeepHolesAndExactGenerationsWithoutAllocatingToTheCursor(uint target)
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.RestoreBindings(new(2, target + 1,
            [new(TreeId, target, uint.MaxValue,
                [new(new(0, 0, 0), 3), new(new(0, 0, 0), uint.MaxValue - 1, 1)])]));
        Assert.True(registry.TryResolveOrigin(target, out var origin));
        Assert.Equal(TreeId, origin);
        Assert.False(registry.TryResolveOrigin(target + 1, out _));
        Assert.False(registry.IsSlotBound(target, 1));
        Assert.False(registry.IsSlotBound(target, 2));
        Assert.False(registry.IsSlotBound(target, 4));
        Assert.Equal(0u, registry.GetMaterialGeneration(target, 3));
        Assert.Equal(1u, registry.GetMaterialGeneration(target, uint.MaxValue - 1));
        Assert.Equal(2, registry.CaptureBindings().Version);
        Assert.Throws<ArgumentException>(() => registry.GetMaterialGeneration(target, uint.MaxValue));
    }

    [Fact]
    public void InterleavedArrivalsAndRetirementsPreserveDurableTargetsAndRejectDuplicates()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var plants = Plantings(7);
        source.Reconcile([plants[1], plants[3], plants[5]], []);
        var bindings = source.CaptureBindings();
        Assert.Throws<ArgumentException>(() => source.Rebuild(source.Baseline,
            [plants[6], plants[0], plants[4], plants[6]]));
        Assert.Same(bindings, source.CaptureBindings());

        var grown = source.Rebuild(source.Baseline, [plants[6], plants[3], plants[2], plants[0]]);
        var returned = grown.Rebuild(grown.Baseline, [plants[1], plants[3]]);
        foreach (var (index, target) in new[] { (1, 1u), (3, 2u), (5, 3u), (0, 4u), (2, 5u), (6, 6u) })
        {
            var id = plants[index].EntityId;
            Assert.Equal(target, grown.TargetIdFor(id));
            Assert.Equal(target, returned.TargetIdFor(id));
            Assert.Equal(index is 0 or 2 or 3 or 6, grown.ResolveCell(index + 1).Owner is not null);
            Assert.Equal(index is 1 or 3, returned.ResolveCell(index + 1).Owner is not null);
        }
        Assert.Equal(3, source.CaptureBindings().Entities.Count);
    }

    [Fact]
    public void PlantingAcrossPageBoundariesKeepsOldAndHiddenOriginsIndependent()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var plants = Plantings(260);
        original.Reconcile(plants.Take(127), []);
        var previous = original.CaptureBindings();
        var next = original.Rebuild(new(Grid, []), plants.Skip(1).ToArray());
        Assert.Same(previous, original.CaptureBindings());
        foreach (var (plant, i) in plants.Select((p, i) => (p, i)))
        {
            uint target = (uint)i + 1;
            Assert.Equal(i < 127, original.TryResolveOrigin(target, out _));
            Assert.True(next.TryResolveOrigin(target, out var id));
            Assert.Equal(plant.EntityId, id);
            Assert.Equal(0u, next.GetMaterialGeneration(target, 1));
            Assert.False(next.IsSlotBound(target, 0));
            Assert.False(next.IsSlotBound(target, 2));
        }
        Assert.False(next.TryResolveOrigin(261, out _));
        Assert.False(next.TryResolveOrigin(0, out _));
        Assert.False(next.TryResolveOrigin(uint.MaxValue, out _));
        Assert.False(next.IsSlotBound(uint.MaxValue, 1));
    }

    private static TimberbornMaterialProjection[] Plantings(int count) =>
        Enumerable.Range(1, count).Select(i => new TimberbornMaterialProjection(
            new Guid(i, 0, 0, new byte[8]), [new(new(0, 0, 0), i)], [TimberbornMaterialPart.Tree("Pine")])).ToArray();
}
