using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class BaselineScanTests
{
    [Theory]
    [InlineData(0, 0, 65536)]
    [InlineData(0, 1, 65537)]
    [InlineData(635, 1, 635)]
    [InlineData(65536, 1, 65536)]
    public void OnlyVerifiedPrefixSurvivesIntoExactPlan(int changedCell, int extraSlices, int expected)
    {
        var grid = new FireGrid(65537, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, changedCell == 0 ? [] : [changedCell]);
        var source = new Backend(grid);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1);
        var scan = new TimberbornBaselineScan();
        coordinator.StageSettledField(source, 5);
        for (int i = 0; i <= extraSlices; i++)
        {
            var key = coordinator.PeekSettledMaterial(source, out var cells, out var companion, out var targets, out var slots);
            scan.Advance(key!, registry, cells, companion, targets, slots);
        }
        coordinator.PlanSettledField(source, snapshot =>
        {
            Assert.Equal(expected, scan.CheckedPrefix(snapshot, registry));
            Assert.Equal(expected == grid.CellCount, scan.FullyMatched(snapshot, registry));
            Assert.Equal(0, scan.CheckedPrefix(snapshot with { }, registry));
            Assert.Equal(0, scan.CheckedPrefix(snapshot, new(grid, [])));
            registry.Reconcile([], []);
            Assert.Equal(0, scan.CheckedPrefix(snapshot, registry));
            return true;
        });
        Assert.Equal(1, source.Reads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NewWaterAndReleasedTreesMatchAFullScanEvenAcrossPartialSlices(int slices)
    {
        var grid = new FireGrid(65538, 1, 1);
        var before = new TimberbornNativeMaterialRegistry(grid, []);
        var tree = Guid.NewGuid();
        TimberbornMaterialProjection Project(Guid id, int cell) =>
            new(id, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.Tree("Pine")]);
        before.Reconcile([Project(tree, 4), Project(Guid.NewGuid(), 6)], []);
        var after = new TimberbornNativeMaterialRegistry(new TimberbornMaterialBaseline(grid,
        [
            new(0, FireSimBaselineDefinition.OpenSoil),
            new(1, FireSimBaselineDefinition.Water),
            new(5, FireSimBaselineDefinition.Water),
            new(6, FireSimBaselineDefinition.Badwater),
            new(65535, FireSimBaselineDefinition.Water),
            new(65536, FireSimBaselineDefinition.Badwater)
        ]));
        after.Reconcile([Project(tree, 5)], []);
        var initial = new FireSimMaterialIdentity[grid.CellCount];
        initial[4] = new(1, 1);
        initial[6] = new(2, 1);
        var source = new Backend(grid, initial);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1, initial);
        var scan = new TimberbornBaselineScan();
        coordinator.StageSettledField(source, 5);
        for (int i = 0; i < slices; i++)
        {
            var read = coordinator.PeekSettledMaterial(source, out var cells, out var companion, out var targets, out var slots);
            scan.Advance(read!, before, cells, companion, targets, slots);
        }
        coordinator.PlanSettledField(source, snapshot =>
        {
            var full = TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, after, null);
            Assert.Equal(new[] { 0, 1, 4, 5, 6, 65535, 65536 }, full);
            Assert.Equal(full, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, after, scan));
            var prefix = new List<int>();
            int end = scan.AppendPrefixChanges(snapshot, after, prefix);
            Assert.Equal(Math.Min(grid.CellCount, slices * 65536), end);
            // The incoming tree at 5 belongs solely to the sparse owner pass.
            Assert.Equal(full.Where(i => i != 5 && i < end), prefix.OrderBy(i => i));
            Assert.Equal(0, scan.AppendPrefixChanges(snapshot with { }, after, []));
            before.Reconcile([], [tree]);
            Assert.Equal(0, scan.AppendPrefixChanges(snapshot, after, []));
            return true;
        });
    }

    [Theory]
    [InlineData("same")]
    [InlineData("rest")]
    [InlineData("soil")]
    public void OwnerSlicesRequireEverySlotOfTheSameBaselineAndLayout(string betweenSlices)
    {
        const int count = 1025;
        var grid = new FireGrid(count, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, []);
        var tree = new TimberbornMaterialProjection(Guid.NewGuid(),
            Enumerable.Range(0, count).Select(i => new TimberbornMaterialFootprintSlot(new(i, 0, 0), i)),
            [TimberbornMaterialPart.Tree("Pine")]);
        registry.Reconcile([tree], []);
        var initial = Enumerable.Range(1, count).Select(i => new FireSimMaterialIdentity(1, (uint)i)).ToArray();
        var scan = new TimberbornBaselineScan();
        void Check(int slices, bool expected)
        {
            var backend = new SoilBackend(grid, initial);
            var coordinator = new FireSimStepCoordinator(count, 1, initial);
            coordinator.StageSettledField(backend, 5);
            for (int i = 0; i < slices; i++)
            {
                if (betweenSlices != "same" && i > 0)
                {
                    coordinator.PlanSettledField(backend, snapshot => snapshot.Tick);
                    if (betweenSlices == "soil") coordinator.RefreshSoil(backend, [new(0, (byte)i)]);
                    coordinator.Tick(backend);
                    coordinator.StageSettledField(backend, 5);
                }
                var read = coordinator.PeekSettledMaterial(backend, out var cells, out var companion, out var targets, out var slots);
                scan.Advance(read!, registry, cells, companion, targets, slots);
            }
            coordinator.PlanSettledField(backend, snapshot =>
            {
                Assert.Equal(expected, scan.FullyMatched(snapshot, registry));
                Assert.Equal(expected, scan.ChangedFootprints(snapshot, registry) is not null);
                Assert.Equal(TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, null),
                    TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, scan));
                Assert.False(scan.FullyMatched(snapshot with { }, registry));
                if (slices > 1)
                    Assert.Equal(expected, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, null).Count == 0);
                return true;
            });
        }
        Check(1, false);
        Check(2, true);
        Check(1, false);
        (initial[^1], initial[^2]) = (initial[^2], initial[^1]);
        Check(3, false);
        (initial[^1], initial[^2]) = (initial[^2], initial[^1]);
        initial[^1] = default;
        Check(3, false);
    }

    [Theory]
    [InlineData("rest", 65537)]
    [InlineData("new-capture", 65536)]
    [InlineData("new-registry", 65536)]
    [InlineData("new-desired", 65536)]
    public void OnlyUnchangedBaselineAndLayoutCanFinishThePreviousSlice(string change, int expected)
    {
        var grid = new FireGrid(65537, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, []);
        var source = new Backend(grid);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1);
        var scan = new TimberbornBaselineScan();
        FireSimStepCoordinator.SettledMaterialRead Advance()
        {
            var read = coordinator.PeekSettledMaterial(source, out var cells, out var companion, out var targets, out var slots);
            scan.Advance(read!, registry, cells, companion, targets, slots);
            return read!;
        }

        coordinator.StageSettledField(source, 5);
        var first = Advance();
        Assert.Equal(65536, coordinator.PlanSettledField(source, s => scan.CheckedPrefix(s, registry)));
        coordinator.Tick(source);
        coordinator.StageSettledField(source, 5);
        if (change == "new-capture") coordinator.StageSettledField(source, 5);
        if (change == "new-registry") registry = new(grid, []);
        if (change == "new-desired") registry.Reconcile([], []);
        var next = Advance();
        Assert.NotSame(first, next);
        coordinator.PlanSettledField(source, snapshot =>
        {
            Assert.False(first.Matches(snapshot));
            Assert.True(next.Matches(snapshot));
            Assert.Equal(expected, scan.CheckedPrefix(snapshot, registry));
            Assert.Equal(expected == grid.CellCount, scan.FullyMatched(snapshot, registry));
            Assert.False(scan.FullyMatched(snapshot with { }, registry));
            return true;
        });
    }

    [Theory]
    [InlineData("rest", true)]
    [InlineData("partial", false)]
    [InlineData("different-read", false)]
    [InlineData("fresh-capture", false)]
    [InlineData("mutated-layout", false)]
    [InlineData("sibling", false)]
    [InlineData("baseline", false)]
    public void RestockOnlyCarriesACompleteScanAcrossTheSameField(string scenario, bool retained)
    {
        const int last = 65536; // Beyond the first slice.
        var grid = new FireGrid(last + 1, 1, 1);
        var id = Guid.NewGuid();
        TimberbornInitialMaterialBody Warehouse(string good) =>
            new(id, "SmallWarehouse.IronTeeth", TimberbornInitialBodyShape.Stockpile,
                [new(new(0, 0, 0), last)], [], [new(new(TimberbornNativeInventoryRole.Stockpile, "Stockpile"),
                    true, [new(good, 1)])], [new("Log", 3)]);
        var prior = new TimberbornNativeMaterialRegistry(grid, []);
        prior.Reconcile([Warehouse("Log").Material], []);
        var changes = new MaterialLayoutUpdates { RefreshBaseline = scenario == "baseline" };
        changes.RefreshMaterial(Warehouse("Plank"));
        var next = prior.WithUpdates(changes, new(grid, [], [], []));
        var owners = new FireSimMaterialIdentity[grid.CellCount];
        owners[last] = new(1, 1);
        var backend = new Backend(grid, owners);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1, owners);
        var scan = new TimberbornBaselineScan();
        void Advance(TimberbornNativeMaterialRegistry registry)
        {
            var read = coordinator.PeekSettledMaterial(backend, out var cells, out var companion, out var targets, out var slots);
            scan.Advance(read!, registry, cells, companion, targets, slots);
        }

        coordinator.StageSettledField(backend, 5);
        Advance(prior);
        if (scenario != "partial") Advance(prior);
        coordinator.PlanSettledField(backend, snapshot =>
        {
            Assert.Equal(scenario != "partial", scan.FullyMatched(snapshot, prior));
            var field = scenario == "different-read" ? snapshot with { } : snapshot;
            Assert.Equal(scenario != "baseline", scan.TryKeepBuildingSlots(changes, prior, next, field));
            return true;
        });
        coordinator.Tick(backend);
        coordinator.StageSettledField(backend, 5);
        if (scenario == "fresh-capture") coordinator.StageSettledField(backend, 5);
        if (scenario == "mutated-layout") next.Reconcile([], [id]);
        if (scenario == "sibling") next = prior.WithUpdates(changes, new(grid, [], [], []));
        Advance(next);
        coordinator.PlanSettledField(backend, snapshot =>
        {
            Assert.Equal(retained, scan.FullyMatched(snapshot, next));
            Assert.Equal(retained ? grid.CellCount : last, scan.CheckedPrefix(snapshot, next));
            var full = TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, next, null);
            Assert.Equal(full, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, next, scan));
            Assert.Equal(scenario == "mutated-layout", full.Contains(last));
            return true;
        });
    }

    [Theory]
    [InlineData("accepted", true)]
    [InlineData("rejected", false)]
    [InlineData("other-batch", false)]
    [InlineData("other-field", false)]
    [InlineData("different-registry", false)]
    [InlineData("new-desired", false)]
    [InlineData("wrong-material", false)]
    public void OnlyThePlannedColdTransferCanCompleteTheWholeScan(string scenario, bool accelerated)
    {
        // The water cell is deliberately outside the first ordinary slice.
        var grid = new FireGrid(65537, 1, 1);
        const int last = 65536;
        var water = FireSimBaselineDefinition.Water;
        var source = new WaterBackend(grid, scenario == "rejected");
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1);
        var scan = new TimberbornBaselineScan();
        TimberbornNativeMaterialRegistry MakeRegistry() => new(new TimberbornMaterialBaseline(grid, [new(last, water)]));
        var registry = scenario == "wrong-material" ? new TimberbornNativeMaterialRegistry(grid, []) : MakeRegistry();
        FireSimMaterialHandoffBatch Batch() => new(1, [FireSimMaterialHandoffRequest.SetBaseline(last, default, water)]);
        var batch = Batch();
        coordinator.StageSettledField(source, 5);
        var before = coordinator.PlanSettledField(source, _ => coordinator.PlanningSequence!);
        scan.ExpectHandoff(before, registry, batch);
        if (scenario == "other-field")
        {
            coordinator.StageSettledField(source, 5);
            coordinator.PlanSettledField(source, _ => true);
        }
        if (scenario == "different-registry") registry = MakeRegistry();
        if (scenario == "new-desired") registry.Reconcile([], []);
        var step = coordinator.TryHandoffMaterial(source, scenario == "other-batch" ? Batch() : batch,
            receipt => Assert.Equal(scenario != "rejected", receipt.Accepted));
        Assert.NotNull(step);
        coordinator.StageSettledField(source, 5);
        var read = coordinator.PeekSettledMaterial(source, out var cells, out var companion, out var targets, out var slots);
        scan.Advance(read!, registry, cells, companion, targets, slots);
        coordinator.PlanSettledField(source, snapshot =>
        {
            Assert.Equal(accelerated, scan.FullyMatched(snapshot, registry));
            Assert.Equal(accelerated ? grid.CellCount : last, scan.CheckedPrefix(snapshot, registry));
            var full = TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, null);
            Assert.Equal(full, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, scan));
            Assert.Equal(scenario is "wrong-material" or "rejected", full.Contains(last));
            return true;
        });
    }

    [Theory]
    [InlineData("direct", true)]
    [InlineData("incomplete", false)]
    [InlineData("same-slot", true)]
    [InlineData("new-generation", true)]
    [InlineData("changed-read", false)]
    [InlineData("changed-baseline", false)]
    [InlineData("changed-source", false)]
    [InlineData("changed-destination", false)]
    [InlineData("two-edits", false)]
    public void ACompleteMatchCanLimitOneRebuildToItsOldAndNewFootprints(string scenario, bool limited)
    {
        var grid = new FireGrid(65537, 1, 1);
        var prior = new TimberbornNativeMaterialRegistry(grid, []);
        var id = Guid.NewGuid();
        TimberbornMaterialProjection Tree(int a, int b, uint generation = 0) =>
            new(id, [new(new(0, 0, 0), a), new(new(1, 0, 0), b)], [TimberbornMaterialPart.Tree("Pine")], generation);
        prior.Reconcile([Tree(8, 2)], []);
        var owners = new FireSimMaterialIdentity[grid.CellCount];
        owners[8] = new(1, 1);
        owners[2] = new(1, 2);
        var backend = new Backend(grid, owners);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1, owners);
        var scan = new TimberbornBaselineScan();
        coordinator.StageSettledField(backend, 5);
        var read = coordinator.PeekSettledMaterial(backend, out var cells, out var companion, out var targets, out var slots);
        scan.Advance(read!, prior, cells, companion, targets, slots);
        if (scenario != "incomplete") scan.Advance(read!, prior, cells, companion, targets, slots);

        var baseline = scenario == "changed-baseline"
            ? new TimberbornMaterialBaseline(grid, [new(15, FireSimBaselineDefinition.Water)]) : prior.Baseline;
        var replacement = scenario switch
        {
            "same-slot" => Tree(8, 2),
            "new-generation" => Tree(8, 2, 1),
            _ => Tree(2, 65536)
        };
        var next = prior.Rebuild(baseline, [replacement]);
        if (scenario == "changed-source") prior.Reconcile([], [id]);
        if (scenario == "changed-destination") next.Reconcile([Tree(4, 5)], []);
        if (scenario == "two-edits") next = next.Rebuild(baseline, [Tree(4, 5)]);

        coordinator.PlanSettledField(backend, settled =>
        {
            var snapshot = scenario == "changed-read" ? settled with { } : settled;
            var full = TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, next, null);
            if (scenario == "direct") Assert.Equal(new[] { 2, 8, 65536 }, full);
            if (scenario == "same-slot") Assert.Empty(full);
            if (scenario == "new-generation") Assert.Equal(new[] { 2, 8 }, full);
            Assert.Equal(limited, scan.ChangedFootprints(snapshot, next) is not null);
            Assert.Equal(full, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, next, scan));
            return true;
        });
    }

    [Theory]
    [InlineData("wet", true)]
    [InlineData("heat", true)]
    [InlineData("air", true)]
    [InlineData("fuel", true)]
    [InlineData("soil", true)]
    [InlineData("terrain", false)]
    [InlineData("flammability", false)]
    [InlineData("recapture", false)]
    [InlineData("new-desired", false)]
    public void OnlyAnUnchangedStaticBaselineCarriesTheCheckedPrefix(string edit, bool carries)
    {
        var grid = new FireGrid(65537, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, []);
        var backend = new EditedField(grid);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1);
        var scan = new TimberbornBaselineScan();
        void Slice()
        {
            var read = coordinator.PeekSettledMaterial(backend, out var cells, out var companion, out var targets, out var slots);
            scan.Advance(read!, registry, cells, companion, targets, slots);
        }

        coordinator.StageSettledField(backend, 5);
        Slice();
        Assert.Equal(65536, coordinator.PlanSettledField(backend, snapshot => scan.CheckedPrefix(snapshot, registry)));
        if (edit == "soil") coordinator.RefreshSoil(backend, [new(0, 3)]);
        else if (edit == "wet") coordinator.RegisterChange(new(0, SetWater: 1));
        else
        {
            coordinator.RegisterChange(new(0, AddHeat: 1));
            backend.Word = edit switch
            {
                "terrain" => PackedCell.SetTerrain(0, 1),
                "flammability" => PackedCell.SetFlammability(0, 1),
                "air" => 1u << 16,
                "fuel" => 1,
                _ => PackedCell.SetHeat(0, 1)
            };
        }
        coordinator.Tick(backend);
        coordinator.StageSettledField(backend, 5);
        if (edit == "recapture") coordinator.StageSettledField(backend, 5);
        if (edit == "new-desired") registry.Reconcile([], []);
        Slice();
        coordinator.PlanSettledField(backend, snapshot =>
        {
            Assert.Equal(carries, scan.FullyMatched(snapshot, registry));
            Assert.Equal(0, scan.CheckedPrefix(snapshot with { }, registry));
            var full = TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, null);
            Assert.Equal(full, TimberbornDesiredMaterialReconciliation.ChangedCells(snapshot, registry, scan));
            return true;
        });
    }

    private sealed class EditedField(FireGrid grid) : Backend(grid), IFireSimFieldDeltaBackend,
        IFireSimColdEditBackend, IFireSimSoilWriter
    {
        public bool ReportsTransport => true;
        public bool ReportsInputs => true;
        public uint Word;
        public void CompleteColdEdit(uint tick, int count, int materials) { }
        public void UploadSoil(uint[] companions, int start, int count) { }
        void IFireSimStepBackend.ResetDeltaCounter(uint tick) { }
        void IFireSimStepBackend.ApplyExternalChanges(uint tick, FireSimChange[] changes) { }
        void IFireSimStepBackend.Simulate(uint tick) { }
        void IFireSimStepBackend.SwapBuffers(uint tick) { }
        CellDelta[] IFireSimStepBackend.ReadDeltas(uint tick) => [new(0, 0, PackedCell.SetWater(0, 1))];
        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
        {
            patch.Apply(0, 0, Word, 0, 0);
            return (ushort)Word == 0 ? [] : [new(0, 0, (ushort)Word)];
        }
    }

    private sealed class SoilBackend(FireGrid grid, FireSimMaterialIdentity[] owners)
        : Backend(grid, owners), IFireSimSoilWriter
    {
        public void UploadSoil(uint[] companions, int start, int count) { }
    }

    private sealed class WaterBackend(FireGrid grid, bool rejected) : Backend(grid),
        IFireSimColdEditBackend, IFireSimMaterialHandoffBackend
    {
        public int MaterialHandoffCapacity => 1;
        public void CompleteColdEdit(uint tick, int count, int materials) { }
        public void PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) { }
        public uint[] ReadMaterialHandoffHeader() => rejected ? [1, 2, 1, 0] : [1, 1, 1, uint.MaxValue];
        public uint[] ReadMaterialHandoffReceipts(int count)
        {
            var water = FireSimBaselineDefinition.Water;
            uint cell = (uint)(SnapshotGrid.CellCount - 1);
            return rejected ? [cell, 0, 0, 0, 0, 0, 0, 0, 0, 2] :
                [cell, 0, 0, 0, 0, 0, 0, water.PackedMaterial, water.CompanionMaterial, 1];
        }
        void IFireSimStepBackend.ResetDeltaCounter(uint tick) { }
        void IFireSimStepBackend.ApplyExternalChanges(uint tick, FireSimChange[] changes) { }
        CellDelta[] IFireSimStepBackend.ReadDeltas(uint tick) => [];
    }

    private class Backend(FireGrid grid, FireSimMaterialIdentity[]? owners = null) : IFireSimRestBackend
    {
        internal int Reads { get; private set; }
        public FireGrid SnapshotGrid => grid;
        public FireSimParameters SnapshotParameters => FireSimParameters.Default;
        public uint SnapshotSeed => 17;
        public FireSimSnapshotBuffers ReadSnapshotBuffers()
        {
            Reads++;
            int n = grid.CellCount;
            return new(new ushort[n], new uint[n], new uint[n],
                owners?.Select(owner => owner.TargetId).ToArray() ?? new uint[n],
                owners?.Select(owner => owner.SlotId).ToArray() ?? new uint[n]);
        }
        public void CompleteRest(uint tick) { }
        public void ResetDeltaCounter(uint tick) => throw new NotSupportedException();
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => throw new NotSupportedException();
        public void Simulate(uint tick) => throw new NotSupportedException();
        public CellDelta[] ReadDeltas(uint tick) => throw new NotSupportedException();
        public void SwapBuffers(uint tick) => throw new NotSupportedException();
    }
}
