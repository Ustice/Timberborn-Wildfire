using Wildfire.Core;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

public sealed record TimberbornQaDeltaStimulusSustainedHeatState(
    int CellIndex,
    int X,
    int Y,
    int Z,
    ushort SetCell,
    string TargetSource,
    int RequestedCycleCount,
    int CompletedCycleCount = 0,
    int? QueuedCycleNumber = null,
    uint? LastCompletedTick = null,
    bool QueueFullFieldState = false,
    IReadOnlyList<int>? CellIndices = null,
    byte? SetSmoke = null,
    byte? SetSmokeContamination = null)
{
    public int RemainingCycleCount => Math.Max(0, RequestedCycleCount - CompletedCycleCount);

    public bool IsActive => CompletedCycleCount < RequestedCycleCount;
}

// Keep the queued cycle until the simulator delivers a result. Retrying
// preparation must neither submit the changes twice nor advance the count.
internal sealed class QaExposureCycles
{
    private readonly ITimberbornFireChangeQueue _changes;
    private readonly ITimberbornFireLogSink _log;

    internal QaExposureCycles(ITimberbornFireChangeQueue changes, ITimberbornFireLogSink log)
    {
        _changes = changes;
        _log = log;
    }

    internal TimberbornQaDeltaStimulusSustainedHeatState? State { get; private set; }

    internal void Reset() => State = null;

    internal TimberbornQaDeltaStimulusSustainedHeatState Start(TimberbornQaDeltaStimulusSustainedHeatState request)
    {
        State = request;
        PrepareTick();
        return State;
    }

    internal void PrepareTick()
    {
        if (State is not { IsActive: true, QueuedCycleNumber: null } state) return;

        int cycleNumber = state.CompletedCycleCount + 1;
        IReadOnlyList<int> cellIndices = state.CellIndices is { Count: > 0 } ? state.CellIndices : new[] { state.CellIndex };
        var batch = cellIndices.Select(cell => state.QueueFullFieldState
            ? new FireSimChange(CellIndex: cell, SetCell: state.SetCell,
                SetSmoke: state.SetSmoke, SetSmokeContamination: state.SetSmokeContamination)
            : new FireSimChange(CellIndex: cell, SetHeat: QaIgnitionHeat)).ToArray();
        foreach (var change in batch)
            _changes.RegisterChange(change, "qa_delta_stimulus_sustained_heat", shouldLog: false);

        State = state with { QueuedCycleNumber = cycleNumber };
        _log.Info(
            "wildfire_timberborn_qa_delta_stimulus_sustained_heat_queued " +
            $"target_index={state.CellIndex} " +
            $"x={state.X} " +
            $"y={state.Y} " +
            $"z={state.Z} " +
            $"set_heat={(state.QueueFullFieldState ? PackedCell.Heat(state.SetCell) : QaIgnitionHeat)} " +
            $"set_cell={state.SetCell} " +
            $"set_smoke={FormatNumber(state.SetSmoke)} " +
            $"set_smoke_contamination={FormatNumber(state.SetSmokeContamination)} " +
            $"queue_full_field_state={state.QueueFullFieldState.ToString().ToLowerInvariant()} " +
            $"queued_cells={cellIndices.Count} " +
            $"target_source={TimberbornLog.FormatToken(state.TargetSource)} " +
            $"cycle={cycleNumber} " +
            $"requested_cycles={state.RequestedCycleCount} " +
            $"completed_cycles={state.CompletedCycleCount} " +
            $"remaining_cycles={state.RemainingCycleCount}");
    }

    internal void AfterTick(uint tick)
    {
        if (State is not { QueuedCycleNumber: int cycleNumber } state) return;

        int completedCycleCount = Math.Min(cycleNumber, state.RequestedCycleCount);
        State = state with
        {
            CompletedCycleCount = completedCycleCount,
            QueuedCycleNumber = null,
            LastCompletedTick = tick,
        };
        _log.Info(
            "wildfire_timberborn_qa_delta_stimulus_sustained_heat_completed " +
            $"target_index={State.CellIndex} " +
            $"tick={tick} " +
            $"cycle={completedCycleCount} " +
            $"requested_cycles={State.RequestedCycleCount} " +
            $"completed_cycles={State.CompletedCycleCount} " +
            $"remaining_cycles={State.RemainingCycleCount} " +
            $"active={State.IsActive.ToString().ToLowerInvariant()}");
    }

    private static string FormatNumber(byte? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
}
