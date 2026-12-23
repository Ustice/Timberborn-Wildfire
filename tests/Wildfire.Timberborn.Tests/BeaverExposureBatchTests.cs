namespace Wildfire.Core.Tests;

public sealed partial class TimberbornBeaverFieldBehaviorTests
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
            if (tick == 6)
            {
                var saved = TimberbornWildfirePersistenceSnapshot.Empty with { BeaverBehavior = replay.CaptureState() };
                replay = Create();
                replay.RestoreState(TimberbornWildfirePersistenceCodec.Decode(
                    TimberbornWildfirePersistenceCodec.Encode(saved)).BeaverBehavior);
            }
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
