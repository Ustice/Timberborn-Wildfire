using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.QaFieldText;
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
    private FireSimChange[] _batch = Array.Empty<FireSimChange>();

    internal QaExposureCycles(ITimberbornFireChangeQueue changes, ITimberbornFireLogSink log)
    {
        _changes = changes;
        _log = log;
    }

    internal TimberbornQaDeltaStimulusSustainedHeatState? State { get; private set; }

    internal void Reset()
    {
        State = null;
        _batch = Array.Empty<FireSimChange>();
    }

    internal TimberbornQaDeltaStimulusResult StartCrop(FireGrid grid, string selector,
        TimberbornQaTargetSelector.CropExposureTarget target)
    {
        var (x, y, z) = grid.FromIndex(target.CellIndex);
        var receipt = Start(selector, new(target.CellIndex, x, y, z, QaDeltaStimulusCell,
            target.TargetSource, QaDeltaStimulusSustainedHeatCycleCount), WildfireMaterialClass.Crop);
        return receipt with
        {
            RegisteredBurnDamageTargetCount = target.RegisteredBurnDamageTargetCount,
            RegisteredCropBurnTargetCount = target.RegisteredCropBurnTargetCount,
            RegisteredCropBurnOwnedCellCount = target.RegisteredCropBurnOwnedCellCount,
        };
    }

    internal TimberbornQaDeltaStimulusResult StartBeaver(FireGrid grid, string selector,
        TimberbornBeaverFieldExposureQaTarget? target, QaImportedTargets imported)
    {
        if (target is not { Beaver: { } beaver, CellIndex: int cellIndex })
        {
            string reason = target?.UnavailableReason ?? "beaver_position_unavailable";
            throw new InvalidOperationException(
                $"QA beaver-exposure stimulus requires available beaver position sampling: {reason}.");
        }

        var (x, y, z) = grid.FromIndex(cellIndex);
        var field = imported.At(cellIndex);
        bool toxic = selector == Selectors.ToxicBeaverExposure;
        var request = new TimberbornQaDeltaStimulusSustainedHeatState(
            cellIndex, x, y, z, QaBeaverSmokeExposureStimulusCell,
            toxic ? "beaver_candidate_toxic_smoke_cell" : "beaver_candidate_cell",
            QaDeltaStimulusSustainedHeatCycleCount, QueueFullFieldState: true, CellIndices: target.CellIndices,
            SetSmoke: toxic ? QaBeaverToxicSmokeExposureSmoke : null,
            SetSmokeContamination: toxic ? QaBeaverToxicSmokeExposureContamination : null);
        var receipt = Start(selector, request, field?.MaterialClass ?? WildfireMaterialClass.Unknown);
        return receipt with
        {
            CompanionTargetId = field?.CompanionTargetId ?? 0,
            InitialCell = field?.InitialCell ?? 0,
            BeaverExposureTargetBeaverId = beaver.BeaverId,
            BeaverExposureTargetBeaverX = beaver.X,
            BeaverExposureTargetBeaverY = beaver.Y,
            BeaverExposureTargetBeaverZ = beaver.Z,
            BeaverExposureTargetCandidateCells = target.CellIndices.Count,
            BeaverExposureTargetSampledBeavers = target.SampledBeaverCount,
            BeaverExposureTargetSkippedNoPositionApi = target.SkippedNoPositionApiCount,
            BeaverExposureTargetSkippedBoundedSampling = 0,
        };
    }

    private TimberbornQaDeltaStimulusResult Start(string selector,
        TimberbornQaDeltaStimulusSustainedHeatState request, WildfireMaterialClass material)
    {
        // Only the cycle number changes between steps. Build the inputs once
        // and report what will actually be submitted for this footprint.
        _batch = BuildBatch(request);
        State = request;
        PrepareTick();
        int queued = State.QueuedCycleNumber.HasValue ? _batch.Length : 0;
        return new(selector, State.CellIndex, State.X, State.Y, State.Z, material,
            CompanionTargetId: 0, InitialCell: 0, SetHeat: QaIgnitionHeat, QueuedHeatChangeCount: queued,
            TargetSource: State.TargetSource, SustainedHeatSetCell: State.SetCell,
            SustainedHeatRequestedCycleCount: State.RequestedCycleCount,
            SustainedHeatCompletedCycleCount: State.CompletedCycleCount,
            SustainedHeatRemainingCycleCount: State.RemainingCycleCount,
            SustainedHeatQueuedCycleNumber: State.QueuedCycleNumber,
            SetSmoke: State.SetSmoke, SetSmokeContamination: State.SetSmokeContamination,
            QueuedSmokeChangeCount: State.SetSmoke.HasValue ? queued : null);
    }

    private static FireSimChange[] BuildBatch(TimberbornQaDeltaStimulusSustainedHeatState request)
    {
        // Crop probes heat one existing cell. Only a beaver probe replaces
        // the field values across an entire neighborhood.
        if (request.CellIndices is not { } cells)
            return new[] { new FireSimChange(request.CellIndex, SetHeat: QaIgnitionHeat) };

        var batch = new FireSimChange[cells.Count];
        for (int i = 0; i < cells.Count; i++)
            batch[i] = new(cells[i], SetCell: request.SetCell, SetSmoke: request.SetSmoke,
                SetSmokeContamination: request.SetSmokeContamination);
        return batch;
    }

    internal void PrepareTick()
    {
        if (State is not { IsActive: true, QueuedCycleNumber: null } state) return;

        int cycleNumber = state.CompletedCycleCount + 1;
        foreach (var change in _batch)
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
            $"queued_cells={_batch.Length} " +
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
        if (!State.IsActive) _batch = Array.Empty<FireSimChange>();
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
}
