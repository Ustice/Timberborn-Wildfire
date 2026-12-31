namespace Wildfire.Core.Tests;

public sealed partial class TimberbornBeaverFieldBehaviorTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void WidespreadSmokeKeepsServingResidentsAcrossReloadAndRecoversEveryoneInCleanAir()
    {
        static TimberbornBeaverFieldBehaviorDispatcher Create() => new(
            new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied), new RecordingFireLogSink());

        var ids = Enumerable.Range(0, 233).Select(i => $"resident-{i}").ToArray();
        var smoky = Snapshot(ids.Select(id => Classification(id, respiratory: 1)).ToArray());
        var reversed = Snapshot(smoky.Classifications.Reverse().ToArray());
        var clean = Snapshot(ids.Select(id => Classification(id)).ToArray());
        var control = Create();
        var replay = Create();
        for (uint tick = 1; tick <= 16; tick++)
        {
            if (tick == 6) replay = Reload(replay, Create);
            control.Dispatch(smoky, tick);
            replay.Dispatch(reversed, tick);
            var entries = replay.CaptureState().Entries;
            Assert.Equal(control.CaptureState().Entries.ToArray(), entries.ToArray());
            if (tick < 4) continue;
            Assert.Equal(ids.Length, entries.Count);
            Assert.All(entries, entry => Assert.InRange(tick - entry.LastDecisionTick, 0u, 3u));
        }

        var exposed = replay.CaptureState().Entries;
        Assert.All(exposed, entry => Assert.True(entry.IsExposed && entry.ConsecutiveExposedSamples >= 4));
        replay.Dispatch(clean, 17);
        Assert.All(replay.CaptureState().Entries, entry => Assert.False(entry.IsExposed));
        int remaining = exposed.Max(entry => entry.ConsecutiveExposedSamples) - 1;
        for (uint i = 0; i < remaining; i++) replay.Dispatch(clean, 18 + i);
        Assert.All(replay.CaptureState().Entries, entry => Assert.Equal(0, entry.ConsecutiveExposedSamples));
    }

    [Theory]
    [InlineData(192)]
    [InlineData(233)]
    [InlineData(383)]
    [InlineData(384)]
    [InlineData(512)]
    public void RepeatedToxicPlumesKeepServingResidentsThroughCleanIntervalsAndReload(int population)
    {
        var ids = Enumerable.Range(0, population).Select(i => $"resident-{i:D4}").ToArray();
        var plume = Snapshot(ids.Select(id => Classification(id, respiratory: 1, toxic: 1)).ToArray());
        var reversed = Snapshot(plume.Classifications.Reverse().ToArray());
        var clean = Snapshot(ids.Select(id => Classification(id)).ToArray());
        var applied = TimberbornBeaverFieldBehaviorActuatorStatus.Applied;
        var control = new TimberbornBeaverFieldBehaviorDispatcher(new RecordingActuator(applied), new RecordingFireLogSink());
        var actuator = new RecordingActuator(applied);
        TimberbornBeaverFieldBehaviorDispatcher Create() => new(actuator, new RecordingFireLogSink());
        var replay = Create();

        // Three smoky ticks, one clean. Reload on both sides of the clean boundary.
        for (uint tick = 1; tick <= 512; tick++)
        {
            if (tick is 3 or 4 or 5 or 63 or 64 or 65) replay = Reload(replay, Create);
            bool clear = tick % 4 == 0;
            control.Dispatch(clear ? clean : plume, tick);
            replay.Dispatch(clear ? clean : reversed, tick);
            var rows = replay.CaptureState().Entries;
            Assert.True(rows.SequenceEqual(control.CaptureState().Entries), $"Divergent history at tick {tick}");
            if (!clear) continue;
            Assert.DoesNotContain(rows, row => row.IsExposed);
            // Three complete cycles allow 9 × 64 decisions, enough even for 512 residents.
            if (tick < 12) continue;
            Assert.Equal(population, rows.Count);
            Assert.DoesNotContain(rows, row => tick - row.LastDecisionTick >= 12);
        }

        // Measure the current imbalance without requiring a future fix to reproduce it.
        var workers = actuator.Decisions.GroupBy(d => d.BeaverId).ToArray();
        int Reached(TimberbornBeaverFieldBehaviorAction action) => workers.Count(w => w.Any(d => d.Action == action));
        Assert.Equal(population, workers.Length);
        if (population == 192)
            Assert.Equal(population, Reached(TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown));
        output.WriteLine($"Residents {population}, decisions {workers.Min(w => w.Count())}–{workers.Max(w => w.Count())}, " +
            $"coughed {Reached(TimberbornBeaverFieldBehaviorAction.CoughingWorkSlowdown)}, " +
            $"choked {Reached(TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown)}");
    }

    private static TimberbornBeaverFieldBehaviorDispatcher Reload(
        TimberbornBeaverFieldBehaviorDispatcher source, Func<TimberbornBeaverFieldBehaviorDispatcher> create)
    {
        var saved = TimberbornWildfirePersistenceSnapshot.Empty with { BeaverBehavior = source.CaptureState() };
        var restored = create();
        restored.RestoreState(TimberbornWildfirePersistenceCodec.Decode(
            TimberbornWildfirePersistenceCodec.Encode(saved)).BeaverBehavior);
        return restored;
    }

    [Fact]
    public void MissingObservationsCannotRecoverAWorkerAndAnySmokeSampleKeepsThePenalty()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        var smoke = Classification("a", respiratory: 1);
        dispatcher.Dispatch(Snapshot([smoke, Classification("b", respiratory: 1)]), 10);
        dispatcher.Dispatch(Snapshot([Classification("a"), smoke]), 11);
        dispatcher.Dispatch(Snapshot([smoke, Classification("a")]), 12);
        Assert.Empty(actuator.RecoveredEntries);

        dispatcher.Dispatch(Snapshot([Classification("b"), Classification("b")]), 13);
        Assert.Equal("b", Assert.Single(actuator.RecoveredEntries).BeaverId);
        dispatcher.Dispatch(Snapshot([Classification("a")]), 14);
        Assert.Equal(["b", "a"], actuator.RecoveredEntries.Select(entry => entry.BeaverId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConflictingReportsPreserveRecoveryOrderAndKeepHeatSeparateFromSmoke(bool reverse)
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        dispatcher.Dispatch(Snapshot([Classification("a", respiratory: 1), Classification("b", burn: 1),
            Classification("c", respiratory: 1), Classification("d", respiratory: 1)]), 10);

        // Heat continues b's reaction but lets a recover. Steam keeps c exposed.
        var samples = new[] { Classification("d"), Classification("c"), Classification("b"),
            Classification("a", burn: 1), Classification("b", burn: 1), Classification("c", steam: 1) };
        if (reverse) Array.Reverse(samples);
        dispatcher.Dispatch(Snapshot(samples), 11);
        Assert.Equal(["a", "d"], actuator.RecoveredEntries.Select(entry => entry.BeaverId));

        dispatcher.Dispatch(Snapshot([Classification("c"), Classification("b"), Classification("b", burn: 1)]), 12);
        Assert.Equal(["a", "d", "c"], actuator.RecoveredEntries.Select(entry => entry.BeaverId));
    }

    [Fact]
    public void RecoveryUsesTheFirstValidSavedEntryAndItsOriginalCallbackOrder()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        dispatcher.Dispatch(Snapshot([Classification("a", respiratory: 1), Classification("z", respiratory: 1)]), 1);
        var snapshot = dispatcher.CaptureState();
        var a = snapshot.Entries[0];
        var z = snapshot.Entries[1];
        dispatcher.RestoreState(snapshot with
        {
            Entries = [a with { PersistenceVersion = -1 }, z, a, z with { ConsecutiveExposedSamples = 99 }]
        });
        Assert.Equal([a, z], dispatcher.CaptureState().Entries);
        dispatcher.Dispatch(Snapshot([Classification("a"), Classification("z")]), 2);
        Assert.Equal([z, a], actuator.RecoveredEntries);
    }

    [Fact]
    public void NewResidentsGoFirstEvenWhenPreviousDecisionsWereAtTickZero()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink(),
            new(DecisionCooldownTicks: 1, MaxDecisionsPerDispatch: 2));
        var known = Classification("a", respiratory: 1);
        var first = Classification("z", respiratory: 1);
        dispatcher.Dispatch(Snapshot([known]), 0);
        dispatcher.Dispatch(Snapshot([known, first, Classification("z", toxic: 1)]), 1);

        Assert.Equal(["a", "z", "a"], actuator.Decisions.Select(d => d.BeaverId));
        Assert.Equal(TimberbornBeaverFieldBehaviorVariant.Smoke, actuator.Decisions[1].Variant);
        Assert.Equal(1, dispatcher.Counters.DecisionsSkippedCooldown);
    }

    [Fact]
    public void ACallbackCannotReplaceTheRemainingObservationsInTheOuterBatch()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        dispatcher.Dispatch(Snapshot([]), 1);
        actuator.OnApply = () =>
        {
            actuator.OnApply = null;
            dispatcher.Dispatch(Snapshot([Classification("c", steam: 1)]), 2);
        };
        dispatcher.Dispatch(Snapshot([Classification("b", steam: 1), Classification("a", steam: 1)]), 2);
        Assert.Equal(["a", "c", "b"], actuator.Decisions.Select(d => d.BeaverId));
    }

    [Fact]
    public void ObservationPrecedesTheCallbackButAppliedDoseWaitsForSuccess()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink(),
            new(ToxicSmokeExposureSampleWeight: 4));
        var initial = dispatcher.Counters;
        TimberbornBeaverFieldBehaviorCounters during = default;
        actuator.OnApply = () => during = dispatcher.Counters;

        dispatcher.Dispatch(Snapshot([Classification("a", burn: 1, toxic: 1, maxFire: 1)]), 7);
        Assert.Equal(1, during.FireHeatActiveFlameContacts);
        Assert.Equal(1, during.SmokeExposedSamples);
        Assert.Equal(0, during.FireHeatDecisionsApplied);
        Assert.Equal(0, during.ToxicSmokeExposureAccumulatedSamples);
        Assert.Null(during.LastDecisionTick);
        Assert.Equal(1, dispatcher.Counters.FireHeatDecisionsApplied);
        Assert.Equal(4, dispatcher.Counters.ToxicSmokeExposureAccumulatedSamples);
        Assert.Equal(7u, dispatcher.Counters.LastDecisionTick);

        var saved = dispatcher.CaptureState();
        dispatcher.Clear();
        Assert.Equal(initial with { PersistenceSaveCount = 1 }, dispatcher.Counters);
        dispatcher.RestoreState(saved);
        Assert.Equal(initial with { PersistenceSaveCount = 1, PersistenceLoadCount = 1, TrackedBeaverCount = 1 },
            dispatcher.Counters);
    }

    [Fact]
    public void PublicSnapshotsOwnTheirSamplesAndIncludeEveryExposureCategory()
    {
        var rows = new[] { Classification("a", 1, 2, 3, 4, 5, 6), Classification("b", steam: 2), Classification("c") };
        var report = Snapshot(rows);
        rows[0] = Classification("changed");
        Assert.Equal("a", report.Classifications[0].BeaverId);
        Assert.Equal(2, report.ExposedBeavers);
        Assert.Equal((1, 2, 3, 4, 7, 6), (report.RespiratoryExposureCells, report.BurnExposureCells,
            report.ContaminatedSmokeCells, report.ToxicExposureCells, report.SteamCells, report.TaintedAftermathCells));
    }
}
