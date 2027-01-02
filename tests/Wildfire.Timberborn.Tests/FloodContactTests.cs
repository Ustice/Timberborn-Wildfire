using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class FloodContactTests
{
    private static readonly ushort Fuel = PackedCell.Pack(7, 0, 3, 0, 1, 0);

    [Fact]
    public void TargetedContactsKeepColumnOrderAndShallowFilmsAcrossEmptyLayers()
    {
        var grid = new FireGrid(3, 2, 5);
        var field = new TimberbornInitialEnvironmentCapture(grid, [], [], [
            new(2, 1, 1, 4, 1.5f, 0, 0),
            new(0, 1, 5, 8, 1, 0, 0),
            new(1, 0, 0, 5, 3.0625f, .75f, 0)]);
        var targets = new uint[grid.CellCount];
        targets[1] = targets[19] = targets[11] = 1;

        Assert.Equal(new TimberbornInitialLiquidContact[] {
            new(1, 0, 5, 1, .75f), new(19, 0, 5, .0625, .75f), new(11, 1, 4, 1, 0)
        }, field.ReadContacts(targets));
        Assert.Equal(new[] { 1, 7, 13, 19, 11, 17 }, field.ReadContacts().Select(c => c.CellIndex));
    }

    [Fact]
    public void OnlyContactedOwnedFuelGetsWetIncludingElevatedBadwater()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(1, 1, 6), [], [], [
            new(0, 0, 0, 2, .01f, 0, 100), new(0, 0, 2, 6, 3, .9f, 0)]);
        var sim = Snapshot(capture.Grid, [Fuel, Fuel, Fuel, Fuel, 0, Fuel], [1, 2, 3, 0, 4, 5]);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, null);
        Assert.Equal(new FireSimChange[] { new(0, SetWater: 1), new(2, SetWater: 3) }, changes);
        changes.Clear();
        var drained = new TimberbornInitialEnvironmentCapture(capture.Grid, [], [], [new(0, 0, 0, 6, 0, 0, 20)]);
        TimberbornFloodContact.Append(changes, drained, sim, null);
        Assert.Empty(changes);
    }

    [Fact]
    public void ShallowCrestWetsEachLayerWithoutReducingPendingBucketOrSoilMoisture()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(2, 1, 3), [1], [new(3, 12, 0, true, false)],
            [new(0, 0, 0, 3, 1.01f, 0, 0), new(1, 0, 1, 3, .05f, 0, 0)]);
        var initial = TimberbornInitialEnvironmentProjection.Project(capture);
        Assert.Equal(new byte[] { 3, 0, 1, 3, 0, 0 }, initial.InitialFields.Select(f => f.Wetness));
        var sim = Snapshot(capture.Grid, [Fuel, 0, Fuel, Fuel, Fuel, Fuel], [1, 0, 1, 2, 1, 2])
            with { PendingChanges = [new(2, AddWater: 3)] };
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, null);
        Assert.Equal(new FireSimChange[] { new(0, SetWater: 3), new(2, AddWater: 1), new(3, SetWater: 2) }, changes);
    }

#if WILDFIRE_STEP_MESSAGES
    [Fact]
    public void SoilTraceUsesThePreStepCellAndSkipsFloodAndPendingInputs()
    {
        var field = new TimberbornInitialEnvironmentCapture(new(2, 1, 2), [0, 1],
            [new(2, 13.586f, 0, true, false), new(3, 12, 0, true, false)],
            [new(1, 0, 1, 2, 1, 0, 0)]);
        var sim = Snapshot(field.Grid, [0, 0, 0x1901, Fuel], [0, 0, 7, 8]) with { Tick = 2 };
        sim.CompanionFields[2] = 0x500A02;
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, field, sim, null);
        Assert.Equal(2, changes.Count);
        Assert.Equal("2:7:6401:3:3", SoilExchangeTrace.Describe(sim, field, changes));

        changes.Clear();
        TimberbornFloodContact.Append(changes, field, sim with { PendingChanges = [new(2, AddWater: 1)] }, null);
        Assert.Single(changes);
        Assert.Equal("none", SoilExchangeTrace.Describe(sim, field, changes));
    }

    [Fact]
    public void SoilTraceReportsOverflowInsteadOfPartialEvidence()
    {
        var grid = new FireGrid(48 * 33, 1, 1);
        var field = new TimberbornInitialEnvironmentCapture(grid, [], [], []);
        ushort wet = PackedCell.SetWater(Fuel, 1);
        var sim = Snapshot(grid, Enumerable.Repeat(wet, grid.Width).ToArray(), Enumerable.Repeat(1u, grid.Width).ToArray());
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, field, sim, null);
        Assert.Equal(33, changes.Count);
        Assert.Equal("overflow", SoilExchangeTrace.Describe(sim, field, changes));
    }
#endif

    [Fact]
    public void ResidualFilmDoesNotPreventNormalDryingOrRootUptake()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(2, 1, 2), [0, 1],
            [new(2, 0, 0, false, false), new(3, 12, 0, true, false)],
            [new(0, 0, 1, 2, .003f, 0, 0), new(1, 0, 1, 2, .003f, 0, 0)]);
        var sim = Snapshot(capture.Grid, [0, 0, PackedCell.SetWater(Fuel, 3), Fuel], [0, 0, 1, 2]);
        sim.CompanionFields[3] = (uint)WildfireMaterialClass.Tree;
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim with { Tick = 2 }, null);
        TimberbornFloodContact.Append(changes, capture, sim with { Tick = 3 }, null);
        Assert.Equal(new FireSimChange[] { new(2, SetWater: 2), new(3, SetWater: 1) }, changes);
    }

    [Fact]
    public void LiquidAtOneCellMatchesTheFullWalkAcrossGapsAndPressurizedFloors()
    {
        var grid = new FireGrid(3, 2, 7);
        var capture = new TimberbornInitialEnvironmentCapture(grid, [], [], [
            new(2, 1, 2, 7, 1.01f, .2f, 0),
            new(1, 0, 4, 7, 1, 0, 0),
            new(0, 0, 1, 2, 8, 0, 0),
            new(1, 0, 2, 4, 0, 0, 9),
            new(1, 0, 0, 2, 3, 0, 0),
            new(0, 0, 3, 6, .003f, 0, 0)]);
        var wet = capture.ReadContacts().Select(contact => contact.CellIndex).ToHashSet();
        Assert.Equal(wet.Order(), Enumerable.Range(0, grid.CellCount).Where(capture.HasLiquidAt));
    }

    [Theory]
    [InlineData(1f, false)]
    [InlineData(1.05f, true)]
    public void RisingWaterWetsANewCrownOnlyWhenItReachesTheIncomingCell(float depth, bool reachesCrown)
    {
        var field = new TimberbornInitialEnvironmentCapture(new(2, 1, 2), [], [], [
            new(0, 0, 0, 2, depth, 0, 0), new(1, 0, 0, 2, .01f, 0, 0)]);
        var sim = Snapshot(field.Grid, [Fuel, Fuel, 0, 0], [1, 2, 0, 0])
            with { PendingChanges = [new(1, AddWater: 1)] };
        var tree = new FireSimMaterialDefinition(WildfireMaterialClass.Tree, 8, WildfireAshQuality.Fertile,
            WildfireContaminationBehavior.None, 8, 3, 1);
        var growth = new FireSimMaterialHandoffBatch(1, [
            FireSimMaterialHandoffRequest.Fresh(2, default, new(1, 2), tree),
            FireSimMaterialHandoffRequest.Fresh(3, default, new(2, 2), tree)]);
        var plan = new TimberbornFloodContact(sim, []);
        plan.Prepare(field);
        List<FireSimChange> actual = [];
        Assert.True(TimberbornFloodContact.ShouldPrepareAfter(growth));
        plan.AppendValidated(actual, field, growth, () => Assert.Empty(actual));
        List<FireSimChange> expected = [new(0, SetWater: 3)];
        if (reachesCrown) expected.Add(new(2, SetWater: 2));
        expected.Add(new(1, AddWater: 1));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ARemovedOwnerCannotKeepTheDryingCommandFromItsPreview()
    {
        var field = new TimberbornInitialEnvironmentCapture(new(1, 1, 1), [], [], []);
        var sim = Snapshot(field.Grid, [PackedCell.SetWater(Fuel, 2)], [1]);
        var plan = new TimberbornFloodContact(sim, []);
        plan.Prepare(field);
        var removal = new FireSimMaterialHandoffBatch(1, [FireSimMaterialHandoffRequest.Remove(0, new(1, 1), false)]);
        List<FireSimChange> changes = [];
        Assert.False(TimberbornFloodContact.ShouldPrepareAfter(removal));
        plan.AppendValidated(changes, field, removal, () => { });
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.05f)]
    public void TransfersReplaceOnlyTheirOwnCommandsAndKeepTheSerialOrder(float arrivalDepth)
    {
        var grid = new FireGrid(10, 10, 1);
        var field = new TimberbornInitialEnvironmentCapture(grid, [], [], [
            new(2, 0, 0, 1, .1f, 0, 0), new(4, 0, 0, 1, arrivalDepth, 0, 0),
            new(7, 0, 0, 1, .05f, 0, 0), new(8, 0, 0, 1, .01f, 0, 0)]);
        var cells = new ushort[grid.CellCount];
        var owners = new uint[grid.CellCount];
        foreach (int i in new[] { 0, 2, 7, 8, 48, 96 })
        {
            cells[i] = PackedCell.SetWater(Fuel, 1);
            owners[i] = (uint)i + 1;
        }
        var sim = Snapshot(grid, cells, owners) with { PendingChanges = [new(8, AddWater: 1)] };
        var moves = new FireSimMaterialHandoffBatch(1, [
            FireSimMaterialHandoffRequest.Remove(7, new(8, 1), false),
            FireSimMaterialHandoffRequest.RestoreCaptured(4, default, new(8, 1), 7),
            FireSimMaterialHandoffRequest.Remove(48, new(49, 1), false)]);
        var plan = new TimberbornFloodContact(sim, []);
        plan.Prepare(field);
        List<FireSimChange> changes = [new(7, AddWater: 1)];
        plan.AppendValidated(changes, field, moves, () => Assert.Single(changes));
        List<FireSimChange> expected = [new(7, AddWater: 1), new(2, SetWater: 3)];
        if (arrivalDepth > 0) expected.Add(new(4, SetWater: 2));
        expected.AddRange([new(8, AddWater: 1), new(0, SetWater: 0), new(96, SetWater: 0)]);
        Assert.Equal(expected, changes);
        List<FireSimChange> serial = [];
        TimberbornFloodContact.Append(serial, field, sim, moves);
        Assert.Equal(serial, changes.Skip(1));

        // Only these two drying cells survived the handoff. The queued
        // bucket still combines with water at 8. The vacated source is dry
        // from the planner's perspective even though its column is wet.
        var sparse = new RestrictedReadings(field.ReadContacts().Where(c => c.CellIndex != 7),
            new() { [0] = 0, [96] = 0 });
        List<FireSimChange> selected = [];
        TimberbornFloodContact.Append(selected, sparse, sim, moves);
        Assert.Equal(serial, selected);
    }

    private sealed record RestrictedReadings(IEnumerable<TimberbornInitialLiquidContact> Contacts,
        Dictionary<int, float> Soil) : IFuelMoisture
    {
        public IEnumerable<TimberbornInitialLiquidContact> ReadContacts(uint[]? targetIds) => Contacts;
        public float SoilMoistureAt(int cell) => Soil[cell];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidatedExchangeUsesOneFieldForFloodingSoilAndLooseAsh(bool replaceField)
    {
        var grid = new FireGrid(8, 1, 24);
        var samples = Enumerable.Range(8, 4).Select(i => new TimberbornSurfaceSoilSample(i, 0, .44f, false, true));
        var bank = new TimberbornInitialEnvironmentCapture(grid, Enumerable.Range(0, 8), samples,
            [new(3, 0, 1, 24, 1, 0, 0)]);
        var clean = bank.RefreshFields(samples.Select(s => s with { Contamination = 0, IsContaminated = false }),
            [new(3, 0, 1, 24, 0, 0, 0)]);
        var sim = Snapshot(grid, new ushort[grid.CellCount], new uint[grid.CellCount])
            with { Tick = 2, PendingChanges = [new(10, SetAsh: 0)] };
        sim.Cells[11] = Fuel;
        sim.TargetIds[11] = 1;
        Array.Fill(sim.TransportFields, (WildfireTransportFieldState.Empty with { Ash = 2 }).Pack(), 8, 4);

        // Four piles on the same slice. One loose, one worked, one claimed and one submerged.
        var plan = new TimberbornFloodContact(sim, [9]);
        List<FireSimChange> changes = [];
        plan.Prepare(bank);
        Assert.Throws<InvalidOperationException>(() => plan.AppendValidated(changes, bank, null,
            () => throw new InvalidOperationException("Native field changed")));
        Assert.Empty(changes);
        plan.Prepare(replaceField ? clean : bank);
        var soil = plan.AppendValidated(changes, bank, null, () => Assert.Empty(changes));
        Assert.Equal([new FireSimChange(11, SetWater: 3), new FireSimChange(8, SetAshContamination: 4)], changes);
        Assert.Equal(Enumerable.Range(8, 4).Select(i => new FireSimSoilChange(i, 4)), soil);
    }

    [Fact]
    public void FailedNativeValidationDiscardsWaterPlan()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(1, 1, 1), [], [], [new(0, 0, 0, 1, 1, 0, 0)]);
        var sim = Snapshot(capture.Grid, [Fuel], [1]);
        List<FireSimChange> changes = [];
        Assert.Throws<InvalidOperationException>(() =>
            new TimberbornFloodContact(sim, []).AppendValidated(changes, capture, null,
                () => throw new InvalidOperationException("Terrain changed")));
        Assert.Empty(changes);
        new TimberbornFloodContact(sim, []).AppendValidated(changes, capture, null, () => { });
        Assert.Equal(new FireSimChange(0, SetWater: 3), Assert.Single(changes));
    }

    [Fact]
    public void EarlyContactsWaitForValidationAndRequireTheIdenticalWaterField()
    {
        var wet = new TimberbornInitialEnvironmentCapture(new(1, 1, 1), [], [], [new(0, 0, 0, 1, 1, 0, 0)]);
        var dry = wet.RefreshFields([], [new(0, 0, 0, 1, 0, 0, 0)]);
        var plan = new TimberbornFloodContact(Snapshot(wet.Grid, [Fuel], [1]), []);
        List<FireSimChange> changes = [];
        plan.Prepare(wet);
        Assert.Throws<InvalidOperationException>(() => plan.AppendValidated(changes, wet, null,
            () => throw new InvalidOperationException("Terrain changed")));
        Assert.Empty(changes);

        plan.Prepare(wet);
        plan.AppendValidated(changes, dry, null, () => Assert.Empty(changes));
        Assert.Empty(changes);
        plan.Prepare(wet);
        var checkedField = false;
        plan.AppendValidated(changes, wet, null, () =>
        {
            Assert.Empty(changes);
            checkedField = true;
        });
        Assert.True(checkedField);
        Assert.Equal(new FireSimChange(0, SetWater: 3), Assert.Single(changes));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(7, 3, false)]
    [InlineData(7, 1, true)]
    public void HandoffUsesIncomingFuelAndDestinationWater(int fuel, int water, bool wetMoved)
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(3, 1, 1), [], [], [
            new(0, 0, 0, 1, .5f, 0, 0), new(1, 0, 0, 1, .5f, 0, 0), new(2, 0, 0, 1, .5f, 0, 0)]);
        var sim = Snapshot(capture.Grid, [PackedCell.SetFuel(Fuel, fuel), PackedCell.SetWater(0, water), 0], [1, 0, 0]);
        var handoff = new FireSimMaterialHandoffBatch(1, [
            FireSimMaterialHandoffRequest.Remove(0, new(1, 1), false),
            FireSimMaterialHandoffRequest.RestoreCaptured(1, default, new(1, 1), 0),
            FireSimMaterialHandoffRequest.Fresh(2, default, new(2, 1),
                new(WildfireMaterialClass.Tree, 8, WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 8, 3, 1))]);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, handoff);
        var concurrent = new List<FireSimChange>();
        int caller = Environment.CurrentManagedThreadId;
        int checks = 0;
        var plan = new TimberbornFloodContact(sim, []);
        plan.Prepare(capture);
        plan.AppendValidated(concurrent, capture, handoff, () =>
        {
            Assert.Equal(caller, Environment.CurrentManagedThreadId);
            Assert.Empty(concurrent);
            checks++;
        });
        Assert.Equal(1, checks);
        Assert.Equal(changes, concurrent);
        Assert.Equal(wetMoved ? new[] { 1, 2 } : new[] { 2 }, changes.Select(c => c.CellIndex));
    }

    [Fact]
    public void DryingHonorsSoilStandingWaterAndQueuedInputsAtTheirActualElevations()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(1, 1, 5), [0],
            [new(1, 12, 0, true, false)], [new(0, 0, 3, 5, .1f, 0, 0)]);
        var wet = PackedCell.SetWater(Fuel, 3);
        var sim = Snapshot(capture.Grid, [0, wet, wet, wet, wet], [0, 1, 2, 3, 4]) with
            { PendingChanges = [new(4, AddWater: 1)] };
        List<FireSimChange> changes = [];
        for (uint tick = 123; tick < 123 + PassiveDrying.Interval; tick++)
            TimberbornFloodContact.Append(changes, capture, sim with { Tick = tick }, null);
        Assert.Equal(new FireSimChange(2, SetWater: 2), Assert.Single(changes));

        var dry = new TimberbornInitialEnvironmentCapture(capture.Grid, [0], [new(1, 0, 0, false, false)], []);
        changes.Clear();
        for (uint tick = 123; tick < 123 + PassiveDrying.Interval; tick++)
            TimberbornFloodContact.Append(changes, dry, sim with { Tick = tick }, null);
        Assert.Equal(new[] { 1, 2, 3 }, changes.Select(c => c.CellIndex));
    }

    [Fact]
    public void IrrigationReachesOnlyRootHeightAndFollowsTheLiveSoilBand()
    {
        // Stacked terraces. Both trees start dry. Only the upper soil is irrigated.
        var grid = new FireGrid(1, 1, 6);
        TimberbornInitialEnvironmentCapture Soil(float moisture) => new(grid, [0, 3],
            [new(1, 0, 0, false, false), new(4, moisture, 0, moisture > 0, false)], []);
        var sim = Snapshot(grid, [0, Fuel, Fuel, 0, Fuel, Fuel], [0, 1, 1, 0, 2, 2]);
        Array.Fill(sim.CompanionFields, (uint)WildfireMaterialClass.Tree);
        List<FireSimChange> changes = [];
        uint tick = 99;
        void Cycle(float moisture, int expected)
        {
            var soil = Soil(moisture);
            changes.Clear();
            for (int i = 0; i < PassiveDrying.Interval; i++)
                TimberbornFloodContact.Append(changes, soil, sim with { Tick = tick++ }, null);
            if (expected == PackedCell.Water(sim.Cells[4])) Assert.Empty(changes);
            else Assert.Equal(new FireSimChange(4, SetWater: (byte)expected), Assert.Single(changes));
            sim.Cells[4] = PackedCell.SetWater(sim.Cells[4], expected);
        }
        Cycle(0, 0);
        Cycle(9, 1);
        Cycle(9, 2);
        Cycle(9, 2);
        Cycle(0, 1);
        Cycle(0, 0);
    }

    [Fact]
    public void IrrigationDefersToFloodsPendingChangesAndNewMaterial()
    {
        var grid = new FireGrid(4, 1, 2);
        var capture = new TimberbornInitialEnvironmentCapture(grid, [0, 1, 2, 3],
            Enumerable.Range(4, 4).Select(i => new TimberbornSurfaceSoilSample(i, 13, 0, true, false)),
            [new(0, 0, 1, 2, .1f, 0, 0)]);
        var sim = Snapshot(grid, [0, 0, 0, 0, Fuel, Fuel, Fuel, Fuel], [0, 0, 0, 0, 1, 2, 3, 4])
            with { PendingChanges = [new(5, AddWater: 1)] };
        Array.Fill(sim.CompanionFields, (uint)WildfireMaterialClass.Crop);
        var handoff = new FireSimMaterialHandoffBatch(1, [FireSimMaterialHandoffRequest.Remove(6, new(3, 1), false)]);
        List<FireSimChange> changes = [];
        for (uint tick = 1; tick <= 2; tick++)
        {
            TimberbornFloodContact.Append(changes, capture, sim with { Tick = tick }, handoff, dryingSeconds: 3);
            sim.Cells[4] = PackedCell.SetWater(Fuel, 3);
        }
        Assert.Equal(new FireSimChange[] { new(4, SetWater: 3), new(7, SetWater: 1) }, changes);
    }

    [Fact]
    public void GroupedDryingVisitsTheSameCellsAsThreeSingleStepsIncludingAtRestart()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(99, 1, 1), [], [], []);
        var wet = PackedCell.SetWater(Fuel, 3);
        var sim = Snapshot(capture.Grid, Enumerable.Repeat(wet, 99).ToArray(), Enumerable.Repeat(1u, 99).ToArray());
        for (uint tick = 3950; tick < 4000; tick++)
        {
            List<FireSimChange> ordinary = [], paced = [];
            for (uint offset = 0; offset < 3; offset++)
                TimberbornFloodContact.Append(ordinary, capture, sim with { Tick = tick * 3 + offset }, null);
            TimberbornFloodContact.Append(paced, capture, sim with { Tick = tick }, null, dryingSeconds: 3);
            Assert.Equal(ordinary, paced);
        }
    }

    [Fact]
    public void GroupedChecksRespectAllExclusionsInTheSameStep()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(1, 1, 99), [0],
            [new(1, 12, 0, true, false)], [new(0, 0, 2, 3, .1f, 0, 0)]);
        var wet = PackedCell.SetWater(Fuel, 3);
        var sim = Snapshot(capture.Grid, Enumerable.Repeat(wet, 99).ToArray(), Enumerable.Repeat(1u, 99).ToArray())
            with { PendingChanges = [new(49, AddWater: 1)] };
        sim.TargetIds[0] = 0;
        sim.Cells[96] = PackedCell.SetHeat(wet, 3);
        sim.Cells[97] = PackedCell.SetBurningLevel(wet, 2);
        var handoff = new FireSimMaterialHandoffBatch(1, [FireSimMaterialHandoffRequest.Remove(50, new(1, 1), false)]);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, handoff, dryingSeconds: 3);
        Assert.Equal(new[] { 48, 98 }, changes.Select(change => change.CellIndex));
    }

    private static FireSimSnapshot Snapshot(FireGrid grid, ushort[] cells, uint[] targets) =>
        new(1, grid, 0, FireSimParameters.Default, 0, cells, new uint[cells.Length], new uint[cells.Length],
            targets, targets.Select(id => id == 0 ? 0u : 1u).ToArray(), new(0, [], []), []);
}
