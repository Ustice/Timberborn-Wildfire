using System.Collections;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Slot = Wildfire.Timberborn.Mapping.TimberbornMaterialFootprintSlot;

namespace Wildfire.Timberborn.Tests;

public sealed class CapturedFootprintTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Slot Base = new(new(0, 0, 0), 9);
    private static readonly Slot Top = new(new(0, 0, 1), 3);

    [Fact]
    public void OnlyTheCheckedCopyCanFollowARefreshIntoMaterialPlanning()
    {
        Slot[] input = [Top, Base];
        var body = Body(Array.AsReadOnly(input));
        input[0] = Base;
        Assert.Equal([Base, Top], body.Footprint);
        Assert.Throws<ArgumentException>(() => Body(input));
        Assert.Same(body.Footprint, ((ICollection)body.Footprint).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList<Slot>)body.Footprint)[0] = Top);

        var refreshed = Body(body.Footprint);
        var projection = Project(refreshed.Footprint);
        Assert.Same(body.Footprint, refreshed.Footprint);
        Assert.Same(body.Footprint, projection.Footprint);
        Assert.Same(projection.Footprint, projection.ExposedFootprint);
    }

    [Fact]
    public void OriginalSourceOrderSurvivesUntilAdmissionAndWorldBoundsAreCheckedEveryTime()
    {
        Slot[] input = [Top, Base];
        var water = new TimberbornInitialWaterSource(Owner, "WaterSource", false, input);
        var projection = Project(input);
        input[0] = Base;
        Assert.Equal([Top, Base], water.Footprint);
        Assert.Equal([Top, Base], projection.Footprint);
        var body = Body(projection.Footprint);
        Assert.Equal([Base, Top], body.Footprint);
        var large = new FireGrid(5, 2, 1);
        var small = new FireGrid(3, 3, 1);
        _ = new TimberbornInitialWorldCapture(large, [body], [], [], new(large, [], [], []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TimberbornInitialWorldCapture(small, [body], [], [], new(small, [], [], [])));
    }

    [Fact]
    public void NativeAndIndependentProjectionsAssignTheSameSlotIdsInLocalOrder()
    {
        Slot[] supplied = [Top, new(new(0, 1, 0), 6), new(new(1, 0, 0), 7), Base];
        var positioned = CapturedFootprint.FromBlocks(supplied);
        var body = Body(positioned);
        Assert.Same(positioned, body.Footprint);
        Assert.Equal([9, 7, 6, 3], positioned.Select(slot => slot.CellIndex));
        Assert.Empty(CapturedFootprint.FromBlocks([]));
        Assert.Throws<InvalidOperationException>(() => CapturedFootprint.FromBlocks([Base, Base]));

        var native = new TimberbornNativeMaterialRegistry(new(5, 2, 1), []);
        var independent = new TimberbornNativeMaterialRegistry(new(5, 2, 1), []);
        native.Reconcile([Project(body.Footprint)], []);
        independent.Reconcile([Project(supplied)], []);
        foreach (var slot in supplied)
        {
            var owner = native.ResolveCell(slot.CellIndex).Owner;
            Assert.NotNull(owner);
            Assert.Equal(owner, independent.ResolveCell(slot.CellIndex).Owner);
        }
    }

    [Fact]
    public void EveryMaterialPathRejectsEmptyOrDuplicateSlots()
    {
        Slot[][] invalid =
        [
            [],
            [Base, Top with { CellIndex = Base.CellIndex }],
            [Base, Top with { LocalCoordinates = Base.LocalCoordinates }]
        ];
        foreach (var slots in invalid)
        {
            Assert.Throws<ArgumentException>(() => Body(slots));
            Assert.Throws<ArgumentException>(() => new TimberbornInitialWaterSource(Owner, "WaterSource", false, slots));
            Assert.Throws<ArgumentException>(() => Project(slots));
        }
    }

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(0, -1, 0, 0)]
    [InlineData(0, 0, -1, 0)]
    [InlineData(0, 0, 0, -1)]
    public void BodyAndWaterSourceRejectNegativeCoordinates(int x, int y, int z, int index)
    {
        Slot[] slots = [new(new(x, y, z), index)];
        Assert.Throws<ArgumentException>(() => Body(slots));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialWaterSource(Owner, "WaterSource", false, slots));
    }

    private static TimberbornInitialMaterialBody Body(IEnumerable<Slot> slots) =>
        new(Owner, "Pine", TimberbornInitialBodyShape.Tree, slots, [], [], null);

    private static TimberbornMaterialProjection Project(IEnumerable<Slot> slots) =>
        new(Owner, slots, [TimberbornMaterialPart.Tree("Pine")]);
}
