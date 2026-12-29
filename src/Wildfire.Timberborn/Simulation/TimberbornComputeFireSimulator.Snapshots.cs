using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

internal interface IPlanningSnapshotSource
{
    T WithPlanningSnapshot<T>(Func<FireSimSnapshot, T> plan);
}

public sealed partial class TimberbornComputeFireSimulator : IFireSimValidatedSnapshotSimulator,
    IFireSimSoilWriter, IFireSimInitialMaterialWriter, IFireSimWetnessWriter,
    IFireSimSnapshotInspector, IFireSimSnapshotWriter, IPlanningSnapshotSource
{
    internal void RefreshSoil(IReadOnlyList<FireSimSoilChange> edits)
    {
        ThrowIfDisposed();
        _step.RefreshSoil(this, edits);
    }

    void IFireSimSoilWriter.UploadSoil(uint[] companions, int start, int count) =>
        _materialFields.SetData(companions, start, start, count);

    private uint[]? _cellWords;
#if WILDFIRE_STAGE_TRACE
    private int _planeReads;
    private long _scanDuration;
    internal double ScanMilliseconds => _scanDuration * (1000d / System.Diagnostics.Stopwatch.Frequency);
#endif
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
    private FireSimSnapshotBuffers? _auditReadback;
#endif
    internal TimberbornBaselineScan BaselineScan { get; } = new();
    internal FireSimStepCoordinator.StationarySequence? PlanningSequence => _step.PlanningSequence;

#if WILDFIRE_VERIFY_PROJECTION
    private readonly FireSimSnapshotWorkspace _restProof = new();

    // An independent read invalidates the rest plan and forces the real shader.
    // Compare all five planes and authority, including smoke and falling ash
    // which would be invisible to an empty burn-delta check.
    private sealed record RestPrediction(FireSimSnapshot Before, CellDelta[] Deltas);

    private RestPrediction? PredictRestForComparison()
    {
        if (_step.HasExhaust || _step.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory ||
            _step.PendingChangeCount > _externalChanges.count) return null;
        var captured = _step.CaptureForPlanning(this, _restProof);
        var before = captured with { PendingChanges = Array.Empty<FireSimChange>() };
        if (!FireSimRest.IsStationary(before)) return null;
        if (captured.PendingChanges.Length == 0) return new(before, Array.Empty<CellDelta>());
        var edits = FireSimRest.PredictWetness(before, captured.PendingChanges);
        return edits is null ? null : new(before, edits);
    }

    private void VerifyRestAgainstShader(RestPrediction prediction, GpuFireStepResult result,
        FireSimMaterialHandoffReceipt? receipt = null)
    {
        var before = prediction.Before;
        if (!prediction.Deltas.SequenceEqual(result.Deltas) || result.Tick != unchecked(before.Tick + 1))
            throw new InvalidOperationException("Cold step differs from the full shader deltas or time.");
        foreach (var delta in prediction.Deltas) before.Cells[delta.CellIndex] = delta.NewCell;
        if (receipt is not null)
        {
            foreach (var cell in receipt.Cells)
            {
                int i = cell.CellIndex;
                if (before.Cells[i] != cell.PriorCell || before.CompanionFields[i] != cell.PriorCompanion ||
                    before.TargetIds[i] != cell.Prior.TargetId || before.SlotIds[i] != cell.Prior.SlotId)
                    throw new InvalidOperationException("Cold receipt prior state differs from the independent read.");
                before.Cells[i] = checked((ushort)cell.AppliedCell);
                before.CompanionFields[i] = cell.AppliedCompanion;
                before.TargetIds[i] = cell.Applied.TargetId;
                before.SlotIds[i] = cell.Applied.SlotId;
            }
            // Validate the new active/archive partition independently of the carried field.
            var actual = _step.CaptureSnapshot(this);
            if (actual.MaterialAuthority.LastAttemptToken != receipt.Token || !FireSimRest.IsStationary(actual))
                throw new InvalidOperationException("Cold material step changed activity or authority.");
            FireSimSnapshotInspection.RequireUnchanged(
                before with { Tick = result.Tick, MaterialAuthority = actual.MaterialAuthority }, actual);
            _logSink.Info($"wildfire_field_material_verified tick={result.Tick} count={prediction.Deltas.Length} materials={receipt.Cells.Count}");
            return;
        }
        _step.RequireUnchanged(this, before with { Tick = result.Tick });
        if (prediction.Deltas.Length == 0)
            _logSink.Info($"wildfire_field_rest_verified tick={result.Tick}");
        else
            _logSink.Info($"wildfire_field_wetness_verified tick={result.Tick} count={prediction.Deltas.Length}");
    }
#endif

    void IFireSimRestBackend.CompleteRest(uint tick)
    {
        _visualFieldBindingLifecycle?.MarkUpdated(tick);
#if WILDFIRE_STAGE_TRACE
        _logSink.Info($"wildfire_field_rest tick={tick}");
#endif
    }

    // One word per cell, bounded to the small batches exercised in settlement replays.
    int IFireSimWetnessWriter.WetnessUploadLimit => Application.platform == RuntimePlatform.OSXPlayer ? 6 : 0;

    void IFireSimWetnessWriter.UploadWetness(ReadOnlySpan<CellDelta> edits)
    {
        _step.InvalidateSettledField();
        var word = new uint[1];
        foreach (var edit in edits)
        {
            word[0] = edit.NewCell;
            _readCells.SetData(word, 0, edit.CellIndex, 1);
        }
#if WILDFIRE_STAGE_TRACE
        _logSink.Info($"wildfire_wetness_upload tick={_step.CurrentTick + 1} count={edits.Length}");
#endif
    }

    // Four small buffer writes per new cell. Keep large batches on the
    // compute path and enable partial uploads only on the tested player.
    int IFireSimInitialMaterialWriter.InitializationLimit => Application.platform == RuntimePlatform.OSXPlayer ? 4 : 0;

    void IFireSimInitialMaterialWriter.UploadInitialMaterial(IReadOnlyList<FireSimMaterialCellReceipt> cells)
    {
        _step.InvalidateSettledField();
        var word = new uint[1];
        foreach (var cell in cells)
        {
            int index = cell.CellIndex;
            word[0] = cell.AppliedCell;
            _readCells.SetData(word, 0, index, 1);
            word[0] = cell.AppliedCompanion;
            _materialFields.SetData(word, 0, index, 1);
            word[0] = cell.Applied.TargetId;
            _materialTargetIds.SetData(word, 0, index, 1);
            word[0] = cell.Applied.SlotId;
            _materialHandoff!.Slots.SetData(word, 0, index, 1);
        }
#if WILDFIRE_STAGE_TRACE
        _logSink.Info($"wildfire_initial_upload tick={_step.CurrentTick + 1} count={cells.Count} wet={cells.Count(cell => cell.PriorCell != 0)}");
#endif
    }

    void IFireSimColdEditBackend.CompleteColdEdit(uint tick, int count, int materials)
    {
        // Cold edits write the current buffers in place.
        // Water alone has no visual channel while heat is zero.
        _visualFieldBindingLifecycle?.MarkUpdated(tick);
#if WILDFIRE_STAGE_TRACE
        if (materials == 0) _logSink.Info($"wildfire_field_wetness tick={tick} count={count}");
        else _logSink.Info($"wildfire_field_material tick={tick} count={count} materials={materials}");
#endif
    }

    internal ReadOnlySpan<ushort> SettledFireCells()
    {
        _step.PeekSettledMaterial(this, out var cells, out _, out _);
        return cells;
    }

#if WILDFIRE_SLICE_REGISTRY
    private int _slices;
    private long _peakSlice, _totalSlices;

    internal string TakeSliceProfile()
    {
        var frequency = System.Diagnostics.Stopwatch.Frequency;
        var report = $" fuel_slices={_slices} slice_peak_us={_peakSlice * 1000000 / frequency} slice_total_us={_totalSlices * 1000000 / frequency}";
        _slices = 0;
        _peakSlice = _totalSlices = 0;
        return report;
    }
#endif

    internal void PrepareBaseline(TimberbornNativeMaterialRegistry registry)
    {
#if WILDFIRE_STAGE_TRACE
        long scanStart = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        if (_step.PeekSettledMaterial(this, out var cells, out var companion, out var targets, out var slots) is { } read)
            BaselineScan.Advance(read, registry, cells, companion, targets, slots);
#if WILDFIRE_STAGE_TRACE
        _scanDuration += System.Diagnostics.Stopwatch.GetTimestamp() - scanStart;
#endif
#if WILDFIRE_SLICE_REGISTRY
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (registry.PrepareCopy(512) != 0)
        {
            long duration = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            _slices++;
            _peakSlice = Math.Max(_peakSlice, duration);
            _totalSlices += duration;
        }
#endif
    }

    /// <summary>Construct complete state without publishing an external visual binding or changing a live simulator.</summary>
    public static TimberbornComputeFireSimulator CreateFromSnapshot(FireSimSnapshot snapshot, ComputeShader shader,
        ITimberbornFireLogSink logSink, ITimberbornWindProvider? windProvider = null)
    {
        var upload = TimberbornFireUpload.Restore(snapshot);
        return new(snapshot.Grid, upload, shader, logSink, NullTimberbornGpuVisualFieldSurface.Instance,
            snapshot.Parameters, windProvider ?? NullTimberbornWindProvider.Instance);
    }

    internal bool OwnsSettledCell(int index, FireSimMaterialIdentity identity) => _step.OwnsSettledCell(index, identity);

    public FireSimSnapshotCapability SnapshotCapability => _step.SnapshotCapability;

    // Each review and confirmation gets a separate, synchronous reader. Keep
    // only the identity between lookups, never an array owned by the solver.
    internal Func<int, uint> CreateBurnMaterialReader()
    {
        ThrowIfDisposed();
        var source = _step.PeekSettledMaterial(this, out _, out _, out _);
        if (source is null) return CreatePagedMaterialReader();
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
        var independent = CreatePagedMaterialReader();
        bool reported = false;
#endif
        return cell =>
        {
            if (!ReferenceEquals(source, _step.PeekSettledMaterial(this, out _, out var materials, out _)))
                throw new InvalidOperationException("Fire field changed during burn review.");
            uint word = materials[cell];
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
            if (independent(cell) != word)
                throw new InvalidOperationException("Burn review disagrees with GPU material.");
            if (!reported) _logSink.Info($"wildfire_burn_material_verified tick={_step.CurrentTick}");
            reported = true;
#endif
            return word;
        };
    }

    // Before the first completed step there may be no settled material yet.
    private Func<int, uint> CreatePagedMaterialReader()
    {
        const int pageSize = 2048;
        var pages = new Dictionary<int, uint[]>();
        return cell =>
        {
            int start = cell / pageSize * pageSize;
            if (!pages.TryGetValue(start, out var words))
            {
                ThrowIfDisposed();
                words = new uint[Math.Min(pageSize, Grid.CellCount - start)];
                _materialFields.GetData(words, 0, start, words.Length);
                pages.Add(start, words);
            }
            return words[cell - start];
        };
    }

    public FireSimSnapshot CaptureSnapshot()
    {
        ThrowIfDisposed();
        return _step.CaptureSnapshot(this);
    }

    public ValidatedFireSimSnapshot CaptureValidatedSnapshot()
    {
        ThrowIfDisposed();
        return _step.CaptureValidatedSnapshot(this);
    }

    private FireSimSnapshot? _planningSnapshot;
    internal bool IsPlanningSnapshot(FireSimSnapshot snapshot) =>
        _planningSnapshot is not null && ReferenceEquals(snapshot, _planningSnapshot);

    T IPlanningSnapshotSource.WithPlanningSnapshot<T>(Func<FireSimSnapshot, T> plan)
    {
        ThrowIfDisposed();
        // Only this simulator submits writes to the settled field. Hold the same
        // guard as GPU readback through the final synchronous native recheck.
#if WILDFIRE_VERIFY_PROJECTION
        bool reused = !_step.SettledTransport(this, _step.CurrentTick).IsEmpty;
        FireSimSnapshot? expected = null;
        var result = _step.PlanSettledField(this, snapshot =>
        {
            expected = snapshot;
            return Run(snapshot);
        });
        _step.RequireUnchanged(this, expected!);
        _logSink.Info($"wildfire_settled_plan_verified tick={_step.CurrentTick} reused={reused}");
        return result;
#else
        return _step.PlanSettledField(this, Run);
#endif
        T Run(FireSimSnapshot snapshot)
        {
            ExhaustOutlets.Offer(_step, snapshot);
            _planningSnapshot = snapshot;
            try { return plan(snapshot); }
            finally { _planningSnapshot = null; }
        }
    }

    void IFireSimSnapshotInspector.RequireUnchanged(FireSimSnapshot expected)
    {
        ThrowIfDisposed();
        _step.RequireUnchanged(this, expected);
    }

    HashSet<uint> IFireSimSnapshotInspector.CaptureHotTargets(int minimumHeat)
    {
        ThrowIfDisposed();
#if WILDFIRE_STAGE_TRACE
        int before = _planeReads;
#endif
        var hot = _step.StageSettledField(this, minimumHeat);
#if WILDFIRE_STAGE_TRACE
        // Count the read inside publication only. Independent audits run below.
        _logSink.Info($"wildfire_field_published tick={_step.CurrentTick} full_reads={_planeReads - before} queued={_step.PendingChangeCount}");
#endif
#if WILDFIRE_AUDIT_FIELD_DELTAS
        var gpu = _auditReadback ??= FireSimSnapshotBuffers.Allocate(Grid.CellCount);
        ReadInto(gpu);
        if (_step.PeekSettledMaterial(this, out var cells, out var materials, out var targets, out var slots) is null ||
            !cells.SequenceEqual(gpu.Cells) || !materials.SequenceEqual(gpu.CompanionFields) ||
            !targets.SequenceEqual(gpu.TargetIds) || !slots.SequenceEqual(gpu.SlotIds) ||
            !_step.SettledTransport(this, _step.CurrentTick).SequenceEqual(gpu.TransportFields))
            throw new InvalidOperationException("Settled step differs from the five GPU planes.");
        // Compare the immutable views too. A correct planning workspace alone
        // cannot prove that every changed page reached presentation.
        if (!_step.TryObserveSettledField(this, out var observed, out var air) ||
            observed.Count != gpu.Cells.Length || air.Count != gpu.TransportFields.Length)
            throw new InvalidOperationException("Published field is missing or has different dimensions.");
        for (int i = 0; i < observed.Count; i++)
            if (observed[i] != gpu.Cells[i] || air[i] != gpu.TransportFields[i])
                throw new InvalidOperationException($"Published field differs from GPU cell {i}.");
        _logSink.Info($"wildfire_field_updates_verified tick={_step.CurrentTick} audited_handoffs={BaselineScan.AuditedHandoffs} audited_baselines={BaselineScan.AuditedBaselines}");
#endif
        return hot;
    }

    internal bool HasStationaryField()
    {
        _step.SettledTransport(this, _step.CurrentTick, out var sequence);
        return sequence is not null;
    }

    internal ReadOnlySpan<uint> SettledTransport(uint tick, out FireSimStepCoordinator.StationarySequence? sequence) =>
        _step.SettledTransport(this, tick, out sequence);
    internal bool TryObserveSettledField(out IReadOnlyList<ushort> cells, out IReadOnlyList<uint> transport)
    {
        if (!_step.TryObserveSettledField(this, out cells, out transport)) return false;
#if WILDFIRE_VERIFY_PROJECTION
        if (!cells.SequenceEqual(ReadFireCells()) || !transport.SequenceEqual(ReadTransportFields()))
            throw new InvalidOperationException("Published safety field differs from current fire or smoke.");
        _logSink.Info($"wildfire_settled_observation_verified tick={_step.CurrentTick}");
#endif
        return true;
    }

    FireGrid IFireSimSnapshotBackend.SnapshotGrid => Grid;
    FireSimParameters IFireSimSnapshotBackend.SnapshotParameters => _parameters;
    uint IFireSimSnapshotBackend.SnapshotSeed => _seed;
    FireSimSnapshotBuffers IFireSimSnapshotBackend.ReadSnapshotBuffers()
    {
        // Independent inspections need their own destination. Only the paired
        // development build repeats that full comparison on every fire step.
#if WILDFIRE_VERIFY_PROJECTION
        var buffers = _auditReadback ??= FireSimSnapshotBuffers.Allocate(Grid.CellCount);
#else
        var buffers = FireSimSnapshotBuffers.Allocate(Grid.CellCount);
#endif
        ReadInto(buffers);
        return buffers;
    }

    void IFireSimSnapshotWriter.ReadInto(FireSimSnapshotBuffers destination) => ReadInto(destination);

    private void ReadInto(FireSimSnapshotBuffers buffers)
    {
#if WILDFIRE_STAGE_TRACE
        _planeReads++;
#endif
        var words = _cellWords ??= new uint[Grid.CellCount];
        _readCells.GetData(words);
        for (int cell = 0; cell < buffers.Cells.Length; cell++)
            buffers.Cells[cell] = checked((ushort)words[cell]);
        _readTransportFields.GetData(buffers.TransportFields);
        _materialFields.GetData(buffers.CompanionFields);
        _materialTargetIds.GetData(buffers.TargetIds);
        _materialHandoff!.Slots.GetData(buffers.SlotIds);
    }
}
