using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

// Synthetic density fixture. Two occupied birch cells and one soil block
// per tier. The full footprint intentionally leaves no room for paths.
public sealed class VerticalTreeFarmTests
{
    private const int Side = 15, Tiers = 8, Area = Side * Side;
    private static readonly FireGrid Grid = new(Side, Side, Tiers * 3);
    private static readonly TimberbornMaterialPart Birch = TimberbornMaterialPart.Tree("Birch");

    [Fact]
    public void ReplantingAMiddleTierPreservesAllOtherOwnersAndHistoricalOriginsAcrossRestore()
    {
        var original = Farm();
        var registry = new TimberbornNativeMaterialRegistry(TimberbornMaterialBaseline.FromEnvironment(FarmEnvironment()));
        registry.Reconcile(original, []);
        var initial = registry.CaptureBindings();
        Assert.Equal(1800, initial.Entities.Count);
        Assert.Equal(3600, registry.DesiredCells.Count);

        var replanted = (TimberbornMaterialProjection[])original.Clone();
        for (int i = 3 * Area; i < 4 * Area; i++)
            replanted[i] = new(TreeId(i + original.Length), original[i].Footprint, [Birch]);
        var changed = registry.Rebuild(registry.Baseline, replanted);
        Assert.Equal(3600, changed.DesiredCells.Count);
        var restored = new TimberbornNativeMaterialRegistry(registry.Baseline);
        restored.RestoreBindings(changed.CaptureBindings());
        restored.Reconcile(replanted.Reverse(), []);
        Assert.Equal(3600, restored.DesiredCells.Count);
        var owners = new HashSet<uint>();
        for (int i = 0; i < replanted.Length; i++)
        {
            var projection = replanted[i];
            uint target = changed.TargetIdFor(projection.EntityId);
            Assert.True(owners.Add(target));
            uint previous = registry.TargetIdFor(original[i].EntityId);
            Assert.Equal(i / Area == 3, previous != target);
            Assert.True(restored.TryResolveOrigin(previous, out var origin));
            Assert.Equal(original[i].EntityId, origin);
            foreach (var slot in projection.Footprint)
            {
                var cell = changed.ResolveCell(slot.CellIndex);
                Assert.Single(cell.Contributors);
                Assert.Equal(projection.EntityId, cell.Owner!.Value.EntityId);
                Assert.Equal(target, cell.Owner.Value.TargetId);
                Assert.Equal(cell.Owner, restored.ResolveCell(slot.CellIndex).Owner);
                Assert.Equal(previous, registry.ResolveCell(slot.CellIndex).Owner!.Value.TargetId);
            }
        }
        Assert.Same(initial, registry.CaptureBindings());
    }

    [Fact]
    public void FloodingTwoSeparatedTiersOnlyWetsTheRootsOnThoseTiers()
    {
        var environment = FarmEnvironment();
        var registry = new TimberbornNativeMaterialRegistry(TimberbornMaterialBaseline.FromEnvironment(environment));
        registry.Reconcile(Farm(), []);
        var cells = new ushort[Grid.CellCount];
        var targets = new uint[Grid.CellCount];
        var slots = new uint[Grid.CellCount];
        foreach (var (index, cell) in registry.DesiredCells)
        {
            cells[index] = cell.PackedDefinition;
            targets[index] = cell.Owner!.Value.TargetId;
            slots[index] = cell.Owner.Value.SlotId;
        }
        var simulation = new FireSimSnapshot(1, Grid, 0, FireSimParameters.Default, 0, cells,
            new uint[Grid.CellCount], new uint[Grid.CellCount], targets, slots, new(0, [], []), []);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, environment, simulation, null);
        var expected = new[] { 4, 19 }.SelectMany(z => Enumerable.Range(Grid.ToIndex(0, 0, z), Area));
        Assert.Equal(expected, changes.Select(c => c.CellIndex).Order());
        Assert.All(changes, c => Assert.Equal(new FireSimChange(c.CellIndex, SetWater: 3), c));
    }

    private static Guid TreeId(int index) => new(index + 1, 0, 0, new byte[8]);

    private static TimberbornMaterialProjection[] Farm() =>
        Enumerable.Range(0, Tiers * Area).Select(i =>
        {
            int tier = i / Area;
            int root = Grid.ToIndex(i % Side, i / Side % Side, 3 * tier + 1);
            return new TimberbornMaterialProjection(TreeId(i),
                [new(new(0, 0, 0), root), new(new(0, 0, 1), root + Area)], [Birch]);
        }).ToArray();

    private static TimberbornInitialEnvironmentCapture FarmEnvironment()
    {
        List<int> solid = [];
        List<TimberbornSurfaceSoilSample> soil = [];
        List<TimberbornWaterColumnSample> water = [];
        for (int x = 0; x < Side; x++)
        for (int y = 0; y < Side; y++)
        for (int z = 0; z < Grid.Depth; z += 3)
        {
            solid.Add(Grid.ToIndex(x, y, z));
            soil.Add(new(Grid.ToIndex(x, y, z + 1), 0, 0, false, false));
            if (z is 3 or 18) water.Add(new(x, y, z + 1, z + 3, .5f, 0, 0));
        }
        return new(Grid, solid, soil, water);
    }
}
