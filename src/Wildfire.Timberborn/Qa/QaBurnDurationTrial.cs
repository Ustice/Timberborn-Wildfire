using Wildfire.Core;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// A trial has two timelines. Successful dispatches count toward the requested
// heat, even if its target has already burned out. Only observed fire starts
// the fuel clock.
internal sealed class QaBurnDurationTrial
{
    private const string Source = "qa_burn_duration_stimulus";
    private readonly ITimberbornFireLogSink _log;
    private int _pendingHeatTicks;

    internal TimberbornQaBurnDurationProofState State { get; private set; } = TimberbornQaBurnDurationProofState.Placeholder;

    internal QaBurnDurationTrial(ITimberbornFireLogSink log) => _log = log;

    internal void Reset()
    {
        _pendingHeatTicks = 0;
        State = TimberbornQaBurnDurationProofState.Placeholder;
    }

    internal TimberbornQaBurnDurationStimulusResult Start(TimberbornQaBurnDurationStimulusTarget target,
        ITimberbornQaWorld world, TimberbornSustainedIgnitionScheduler ignition)
    {
        var heat = new FireSimChange(CellIndex: target.CellIndex, SetHeat: QaIgnitionHeat);
        world.RegisterChange(heat, Source);
        _pendingHeatTicks = 1;
        ignition.Start(new[] { heat }, Source);

        int ticks = ignition.DurationTicks;
        const uint timeout = TimberbornQaBurnDurationStimulusTargets.DefaultTimeoutTicks;
        State = new(target.Target, target.CellIndex, target.X, target.Y, target.Z, target.InitialFuel,
            world.LastTick ?? 0, timeout, SustainedHeatTicks: ticks);
        LogState();
        return new(target.Target, target.CellIndex, target.X, target.Y, target.Z, target.MaterialClass,
            target.CompanionTargetId, target.InitialCell, target.InitialFuel, QaIgnitionHeat, timeout,
            ticks, QueuedHeatChangeCount: ticks);
    }

    internal void PrepareTick(string? sustainedInputSource)
    {
        if (sustainedInputSource == Source) _pendingHeatTicks++;
    }

    internal void AfterTick(GpuFireStepResult result)
    {
        if (_pendingHeatTicks > 0)
        {
            int pending = _pendingHeatTicks;
            _pendingHeatTicks = 0;
            if (State.Status == "placeholder") return;
            int applied = Math.Min(State.SustainedHeatTicks, State.SustainedHeatAppliedTicks + pending);
            Publish(State with
            {
                SustainedHeatAppliedTicks = applied,
                SustainedHeatComplete = applied >= State.SustainedHeatTicks,
            });
        }

        if (State.Status == "placeholder" || State.DepletionTick.HasValue || State.TimedOut) return;
        ObserveFuel(result.Tick, result.Deltas);
    }

    private void ObserveFuel(uint tick, IReadOnlyList<CellDelta> deltas)
    {
        // Heat and consumption may appear in separate deltas in either order.
        uint? start = State.BurnStartTick;
        bool depleted = false;
        for (int i = 0; i < deltas.Count; i++)
        {
            var delta = deltas[i];
            if (delta.CellIndex != State.CellIndex) continue;
            if (PackedCell.BurningLevel(delta.OldCell) > 0 || PackedCell.BurningLevel(delta.NewCell) > 0)
                start ??= tick;
            if (PackedCell.Fuel(delta.OldCell) > 0 && PackedCell.Fuel(delta.NewCell) == 0)
                depleted = true;
        }

        if (start is not uint first) return;
        if (!depleted && tick - first < State.TimeoutTicks)
        {
            if (State.BurnStartTick is null) Publish(State with { BurnStartTick = first, Status = "burning" });
            return;
        }

        Publish(State with
        {
            BurnStartTick = first,
            DepletionTick = depleted ? tick : null,
            ElapsedBurnTicks = checked(tick - first + 1),
            TimedOut = !depleted,
            Status = depleted ? "depleted" : "no_depletion_timeout",
        });
    }

    private void Publish(TimberbornQaBurnDurationProofState next)
    {
        if (next == State) return;
        State = next;
        LogState();
    }

    private void LogState() =>
        _log.Info("wildfire_timberborn_qa_burn_duration_status " +
            $"target={State.Target} " +
            $"cell_index={State.CellIndex} " +
            $"x={State.X} " +
            $"y={State.Y} " +
            $"z={State.Z} " +
            $"initial_fuel={State.InitialFuel} " +
            $"queued_tick={State.QueuedTick} " +
            $"burn_start_tick={FormatNumber(State.BurnStartTick)} " +
            $"depletion_tick={FormatNumber(State.DepletionTick)} " +
            $"elapsed_burn_ticks={FormatNumber(State.ElapsedBurnTicks)} " +
            $"timeout_ticks={State.TimeoutTicks} " +
            $"sustained_heat_ticks={State.SustainedHeatTicks} " +
            $"sustained_heat_applied_ticks={State.SustainedHeatAppliedTicks} " +
            $"sustained_heat_complete={State.SustainedHeatComplete.ToString().ToLowerInvariant()} " +
            $"timed_out={State.TimedOut.ToString().ToLowerInvariant()} " +
            $"status={State.Status}");

    private static string FormatNumber(uint? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
}
