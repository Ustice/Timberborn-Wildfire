namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private static FireSimSnapshot Quiet() => FireSimSnapshotValidationTests.Valid() with
    {
        PendingChanges = [],
        Cells = [PackedCell.SetTerrain(PackedCell.SetFuel(0, 15), 1), PackedCell.SetWater(0, 2)]
    };

    [Fact]
    public void AQuietObservationCannotHideLaterFlamesOrMutateDuringCooldown()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        IReadOnlyList<ushort> Observe()
        {
            step.StageSettledField(backend, 5);
            Assert.True(step.TryObserveSettledField(backend, out var cells, out _));
            return cells;
        }
        var quiet = Observe();
        source.Cells[0] = PackedCell.SetBurningLevel(source.Cells[0], 1);
        var burning = Observe();
        source.Cells[0] = PackedCell.SetFuel(source.Cells[0], 0);
        var spent = Observe();
        Assert.Equal(-1, PackedCell.FindBurningFuel(quiet));
        Assert.Equal(0, PackedCell.FindBurningFuel(burning));
        Assert.Equal(-1, PackedCell.FindBurningFuel(spent));
        Assert.Equal(1, PackedCell.BurningLevel(spent[0]));
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)burning)[0] = 0);
    }

    private static FireSimSnapshot LargeQuietField() => QuietField(new(257, 257, 1));

    private static FireSimSnapshot QuietField(FireGrid grid)
    {
        int count = grid.CellCount;
        return Quiet() with
        {
            Grid = grid, Cells = new ushort[count], TransportFields = new uint[count],
            CompanionFields = new uint[count], TargetIds = new uint[count], SlotIds = new uint[count],
            MaterialAuthority = new(0, [], [])
        };
    }

    [Fact]
    public void SkippedObservationsAccumulateAllWetPagesUntilAnIndependentRead()
    {
        var source = LargeQuietField();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new WetnessBackend(source) { FailingStage = "simulate" };
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var empty, out var air));
        ushort wet = PackedCell.SetWater(0, 2);
        foreach (int index in new[] { 4095, 4096, source.Cells.Length - 1 })
        {
            step.PlanSettledField(backend, s => s.Tick);
            step.RegisterChange(new(index, SetWater: 2));
            backend.Deltas = [new(index, 0, wet)];
            step.Tick(backend);
            step.StageSettledField(backend, 5);
        }
        Assert.True(step.TryObserveSettledField(backend, out var flooded, out var sameAir));
        Assert.Same(air, sameAir);
        Assert.Equal(0, empty[4095] | empty[4096] | empty[^1]);
        Assert.Equal(wet, flooded[4095]);
        Assert.Equal(wet, flooded[4096]);
        Assert.Equal(wet, flooded[^1]);
        Assert.Equal(1, backend.Captures);

        step.InvalidateSettledField();
        source.Cells[8193] = wet;
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var fresh, out _));
        Assert.Equal(source.Cells, fresh);
        Assert.Equal(0, flooded[8193]);
    }

    [Fact]
    public void LargeObservationsKeepPriorGrowthAndExposeTheNextIgnitionAcrossPageBoundaries()
    {
        var source = LargeQuietField();
        var grid = source.Grid;
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        IReadOnlyList<ushort> Observe()
        {
            step.StageSettledField(backend, 5);
            Assert.True(step.TryObserveSettledField(backend, out var cells, out _));
            return cells;
        }

        var empty = Observe();
        ushort fuel = PackedCell.SetFuel(0, 3);
        source.Cells[4095] = source.Cells[4096] = source.Cells[^1] = fuel;
        var grown = Observe();
        Assert.Equal(source.Cells, grown);
        Assert.Same(grown, Observe());
        source.Cells[4096] = PackedCell.SetHeat(PackedCell.SetBurningLevel(fuel, 2), 7);
        var fire = Observe();
        source.Cells[4096] = 0;
        var spent = Observe();

        Assert.Equal(grid.CellCount, empty.Count);
        Assert.Equal(0, empty[4095] | empty[4096] | empty[^1]);
        Assert.Equal(fuel, grown[4096]);
        Assert.Equal(-1, PackedCell.FindBurningFuel(grown));
        Assert.Equal(4096, PackedCell.FindBurningFuel(fire));
        Assert.Equal(source.Cells, spent);
        var columns = new FieldColumns();
        columns.SampleHeat(grid, fire, 0, (_, _, _) => false);
        Assert.Equal(7, columns.Peak);
        columns.SampleHeat(grid, spent, 0, (_, _, _) => false);
        Assert.Empty(columns.Readings);
        Assert.Equal(0, columns.Peak);
    }

    [Fact]
    public void RestAdvancesTimeAndNotifiesListenersWithoutTouchingGpuPlanes()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source) { FailingStage = "reset" };
        int observed = 0;
        using var subscription = step.Subscribe(new EmptyListener(() => observed++));
        Assert.Empty(step.StageSettledField(backend, 5));
        for (uint i = 1; i <= 4; i++)
        {
            Assert.Equal(source.Tick + i - 1, step.PlanSettledField(backend, s => s.Tick));
            var result = step.Tick(backend);
            Assert.Equal(source.Tick + i, result.Tick);
            Assert.Empty(result.Deltas);
            Assert.Empty(step.StageSettledField(backend, 5));
            Assert.True(step.TryBorrowSettledField(backend, result.Tick, out var cells, out var transport));
            Assert.True(cells.SequenceEqual(source.Cells));
            Assert.True(transport.SequenceEqual(source.TransportFields));
        }
        Assert.Equal(4, observed);
        Assert.Equal(new uint[] { 5, 6, 7, 8 }, backend.Rested);
        Assert.Equal(1, backend.Captures);
        FireSimSnapshotInspection.RequireUnchanged(source with { Tick = 8 }, step.CaptureSnapshot(backend));
        Assert.Equal(2, backend.Captures);
    }

    [Fact]
    public void BorrowRequiresTheSameCompletedFieldAndNeverStartsARead()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        void Unavailable(Backend reader, uint tick)
        {
            Assert.False(step.TryBorrowSettledField(reader, tick, out var cells, out var transport));
            Assert.True(cells.IsEmpty && transport.IsEmpty);
            Assert.True(step.SettledTransport(reader, tick, out var sequence).IsEmpty);
            Assert.Null(sequence);
        }
        Unavailable(backend, source.Tick);
        step.StageSettledField(backend, 5);
        Assert.True(step.TryBorrowSettledField(backend, source.Tick, out _, out _));
        Unavailable(backend, source.Tick + 1);
        var other = new Backend(source);
        Unavailable(other, source.Tick);
        step.InvalidateSettledField();
        Unavailable(backend, source.Tick);
        Assert.Equal(1, backend.Captures);
        Assert.Equal(0, other.Captures);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("resource")]
    [InlineData("invalidation")]
    [InlineData("capture")]
    [InlineData("other")]
    [InlineData("failed")]
    [InlineData("fresh")]
    public void OnlyTheMatchingCompletedPlanCanRest(string change)
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        if (change != "fresh") step.StageSettledField(backend, 5);
        if (change == "failed")
            Assert.Throws<ApplicationException>(() => step.PlanSettledField<int>(backend, _ => throw new ApplicationException()));
        else step.PlanSettledField(backend, s => s.Tick);
        if (change == "capture") step.CaptureSnapshot(backend);
        if (change == "invalidation") step.InvalidateSettledField();
        if (change == "command") step.RegisterChange(new(0, Ignite: true));
        if (change == "other") backend = new Backend(source);
        if (change == "resource")
        {
            bool spent = false;
            step.TryTickWithInput(backend, new(0, AddWater: 1), () => spent = true);
            Assert.True(spent);
        }
        else step.Tick(backend);
        Assert.Empty(backend.Rested);
        if (change is "command" or "resource") Assert.Single(backend.Applied);
        step.StageSettledField(backend, 5);
        Assert.True(backend.Captures >= (change == "other" ? 1 : 2));
    }

    [Fact]
    public void SwitchingBackendBeforePlanningCannotInheritThePreviousRest()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        step.StageSettledField(new Backend(source), 5);
        var replacement = new Backend(source);
        Assert.Null(step.PlanSettledField(replacement, _ => step.PlanningSequence));
        step.Tick(replacement);
        Assert.Empty(replacement.Rested);
    }

    [Fact]
    public void PaidDropletsExpireWithoutWakingAStationaryField()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        var cloud = new MistCurtain((2 << (2 * MistCurtain.Width)) | 2);
        var empty = new MistColumn[MistCurtain.Width];
        for (int i = 0; i < 2; i++)
        {
            step.StageSettledField(backend, 5);
            step.SettledTransport(backend, step.CurrentTick, out var sequence);
            Assert.NotNull(sequence);
            Assert.True(cloud.Active);
            step.OfferMist(cloud, empty, next => cloud = next);
            step.PlanSettledField(backend, _ => true);
            step.Tick(backend);
            Assert.Equal(i + 1, backend.Rested.Count);
        }
        Assert.False(cloud.Active);
    }

    [Fact]
    public void StationarySequenceSurvivesOnlyACompletedRest()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        FireSimStepCoordinator.StationarySequence Plan()
        {
            step.StageSettledField(backend, 5);
            Assert.Null(step.PlanningSequence);
            step.SettledTransport(backend, step.CurrentTick, out var read);
            var key = step.PlanSettledField(backend, _ => step.PlanningSequence);
            Assert.Same(key, read);
            step.SettledTransport(backend, step.CurrentTick, out var consumed);
            Assert.Null(consumed);
            Assert.Null(step.PlanningSequence);
            return Assert.IsType<FireSimStepCoordinator.StationarySequence>(key);
        }
        var first = Plan();
        step.Tick(backend);
        Assert.Same(first, Plan());
        step.RegisterChange(new(0, AddWater: 1));
        step.Tick(backend);
        var second = Plan();
        Assert.NotSame(first, second);
        Assert.False(second.SharesTransportWith(first));
        step.Tick(backend);
        step.CaptureSnapshot(backend);
        var third = Plan();
        Assert.NotSame(second, third);
        Assert.NotSame(third, Plan());
        step.StageSettledField(backend, 5);
        Assert.Throws<InvalidOperationException>(() => step.PlanSettledField<int>(backend, _ =>
        {
            Assert.NotNull(step.PlanningSequence);
            throw new InvalidOperationException();
        }));
        Assert.Null(step.PlanningSequence);
        step.Tick(backend);
        Assert.Equal(new uint[] { 5, 7 }, backend.Rested);
    }

    [Fact]
    public void AListenerOrderDuringRestInvalidatesTheCarriedRead()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        using var subscription = step.Subscribe(new EmptyListener(() => step.RegisterChange(new(0, Ignite: true))));
        step.StageSettledField(backend, 5);
        step.PlanSettledField(backend, s => s.Tick);
        step.Tick(backend);
        step.StageSettledField(backend, 5);
        Assert.Equal(2, backend.Captures);
        Assert.True(Assert.Single(step.PlanSettledField(backend, s => s.PendingChanges)).Ignite);
    }

    [Fact]
    public void DormancyExcludesHeatFlameUnusualIgnitionAndEveryMovingAtmosphericBit()
    {
        var source = Quiet();
        Assert.True(FireSimRest.IsStationary(source));
        Assert.False(FireSimRest.IsStationary(FireSimSnapshotValidationTests.Valid()));
        Assert.False(FireSimRest.IsStationary(source with { Parameters = source.Parameters with { IgnitionPoint = 3 } }));
        Assert.False(FireSimRest.IsStationary(source with { Parameters = source.Parameters with { FireWaterIgnitionPenalty = uint.MaxValue } }));
        for (int bit = 0; bit < 16; bit++)
        {
            source.TransportFields[1] = 1u << bit;
            Assert.False(FireSimRest.IsStationary(source));
            source.TransportFields[1] = 0;
            source.Cells[1] = (ushort)(1 << bit);
            Assert.Equal(bit is < 4 or (>= 8 and < 13), FireSimRest.IsStationary(source));
            source.Cells[1] = 0;
        }
    }

    [Fact]
    public void RestChecksEveryLaneAndPartialBlockOfBothPlanes()
    {
        uint landed = new WildfireTransportFieldState(0, 0, 0, 2, 7, false).Pack();
        for (int length = 96; length < 160; length++)
        {
            var source = QuietField(new(length, 1, 1));
            Array.Fill(source.Cells, PackedCell.Pack(15, 0, 3, 3, 1, 0));
            for (int i = 0; i < length; i++)
            {
                ushort cold = source.Cells[i];
                source.Cells[i] = PackedCell.SetHeat(cold, 1);
                Assert.False(FireSimRest.IsStationary(source));
                source.Cells[i] = PackedCell.SetBurningLevel(PackedCell.SetFuel(cold, 0), 1);
                Assert.False(FireSimRest.IsStationary(source));
                source.Cells[i] = cold;

                // A valid deposit in one half of a pair cannot hide its neighbor.
                if (i % 2 == 1) source.TransportFields[i - 1] = landed;
                source.TransportFields[i] = landed;
                Assert.True(FireSimRest.IsStationary(source));
                source.TransportFields[i] |= 1u << 31;
                Assert.False(FireSimRest.IsStationary(source));
                source.TransportFields[i] = 1;
                Assert.False(FireSimRest.IsStationary(source));
                source.TransportFields[i] = 0;
                if (i % 2 == 1) source.TransportFields[i - 1] = 0;
            }
        }
    }

    [Fact]
    public void LandedAshAtBatchBoundariesStillUsesTheOriginalCellAndItsSupport()
    {
        // One layer is a cell shorter than the scan batch.
        var source = QuietField(new(129, 127, 5));
        int layer = source.Grid.Width * source.Grid.Height;
        foreach (int i in new[] { layer, layer + 1, layer + 2, source.Cells.Length - 1 })
        {
            source.TransportFields[i] = new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack();
            Assert.False(FireSimRest.IsStationary(source));
            source.CompanionFields[i] = (uint)WildfireMaterialClass.Tree;
            Assert.True(FireSimRest.IsStationary(source));
            source.CompanionFields[i - layer] = (uint)WildfireMaterialClass.Tree;
            Assert.False(FireSimRest.IsStationary(source));
            source.CompanionFields[i - layer] = 0;
            source.TransportFields[i] = 0;
            source.CompanionFields[i] = 0;
        }
        source.Cells[^1] = PackedCell.SetHeat(0, 1);
        Assert.False(FireSimRest.IsStationary(source));
    }

    [Fact]
    public void OnlySupportedCanonicalAshCanRemainAtRest()
    {
        var source = Quiet() with { Grid = new(1, 1, 2) };
        uint ash = new WildfireTransportFieldState(0, 0, 0, 3, 7, false).Pack();
        source.TransportFields[0] = ash;
        Assert.True(FireSimRest.IsStationary(source));
        source.TransportFields[1] = ash;
        Assert.False(FireSimRest.IsStationary(source));
        source.CompanionFields[1] = (uint)WildfireMaterialClass.Tree;
        Assert.True(FireSimRest.IsStationary(source));
        source.CompanionFields[0] = (uint)WildfireMaterialClass.Tree;
        Assert.False(FireSimRest.IsStationary(source));
        source.CompanionFields[1] = (uint)WildfireMaterialClass.Terrain;
        Assert.True(FireSimRest.IsStationary(source));
        source.TransportFields[1] |= 4u << 9;
        Assert.False(FireSimRest.IsStationary(source));
    }

    private sealed class EmptyListener(Action observed) : IFireSimListener
    {
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas)
        {
            Assert.True(deltas.IsEmpty);
            observed();
        }
    }
}
