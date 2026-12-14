using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

internal interface IPlanningSnapshotSource
{
    T WithPlanningSnapshot<T>(Func<FireSimSnapshot, T> plan);
}

public sealed partial class TimberbornComputeFireSimulator : IFireSimValidatedSnapshotSimulator,
    IFireSimRestBackend, IFireSimSnapshotInspector, IPlanningSnapshotSource
{
    private SnapshotReadback? _snapshotReadback;
    internal TimberbornBaselineScan BaselineScan { get; } = new();
    internal FireSimStepCoordinator.StationarySequence? PlanningSequence => _step.PlanningSequence;

#if WILDFIRE_VERIFY_PROJECTION
    private readonly FireSimSnapshotWorkspace _restProof = new();

    // An independent read invalidates the rest plan and forces the real shader.
    // Compare all five planes and authority, including smoke and falling ash
    // which would be invisible to an empty burn-delta check.
    private FireSimSnapshot? PredictRestForComparison()
    {
        if (_step.PendingChangeCount != 0 || _step.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
            return null;
        var before = _step.CaptureForPlanning(this, _restProof);
        return FireSimRest.IsStationary(before) ? before : null;
    }

    private void VerifyRestAgainstShader(FireSimSnapshot before, GpuFireStepResult result)
    {
        if (result.Deltas.Count != 0 || result.Tick != unchecked(before.Tick + 1))
            throw new InvalidOperationException("A stationary step changed fire cells or time.");
        _step.RequireUnchanged(this, before with { Tick = result.Tick });
        _logSink.Info($"wildfire_field_rest_verified tick={result.Tick}");
    }
#endif

    void IFireSimRestBackend.CompleteRest(uint tick)
    {
        _visualFieldBindingLifecycle?.MarkUpdated(tick);
#if WILDFIRE_STAGE_TRACE
        _logSink.Info($"wildfire_field_rest tick={tick}");
#endif
    }

    internal ReadOnlySpan<ushort> SettledFireCells()
    {
        _step.PeekSettledMaterial(this, out var cells, out _, out _);
        return cells;
    }

    internal void PrepareBaseline(TimberbornNativeMaterialRegistry registry)
    {
        if (_step.PeekSettledMaterial(this, out var cells, out var companion, out var targets) is { } read)
            BaselineScan.Advance(read, registry, cells, companion, targets);
    }

    /// <summary>Construct complete state without publishing an external visual binding or changing a live simulator.</summary>
    public static TimberbornComputeFireSimulator CreateFromSnapshot(FireSimSnapshot snapshot, ComputeShader shader,
        ITimberbornFireLogSink logSink, ITimberbornWindProvider? windProvider = null)
    {
        var validated = FireSimSnapshotValidation.ValidateAndClone(snapshot);
        var materials = validated.TargetIds.Select((target, cell) => new WildfireMaterialField(target,
            WildfireMaterialFieldState.Unpack(validated.CompanionFields[cell]))).ToArray();
        return new(validated.Grid, validated.Cells, shader, logSink, NullTimberbornGpuVisualFieldSurface.Instance,
            validated.Parameters, materials, windProvider ?? NullTimberbornWindProvider.Instance, validated);
    }

    internal bool OwnsSettledCell(int index, FireSimMaterialIdentity identity) => _step.OwnsSettledCell(index, identity);

    public FireSimSnapshotCapability SnapshotCapability => _step.SnapshotCapability;

    // One synchronous selection review. Read only pages touching fuel and discard them
    // before the dialog opens. Confirmation must sample the current GPU buffer again.
    internal Func<int, uint> CreateBurnMaterialReader()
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
            return plan(snapshot);
        });
        _step.RequireUnchanged(this, expected!);
        _logSink.Info($"wildfire_settled_plan_verified tick={_step.CurrentTick} reused={reused}");
        return result;
#else
        return _step.PlanSettledField(this, plan);
#endif
    }

    void IFireSimSnapshotInspector.RequireUnchanged(FireSimSnapshot expected)
    {
        ThrowIfDisposed();
        _step.RequireUnchanged(this, expected);
    }

    HashSet<uint> IFireSimSnapshotInspector.CaptureHotTargets(int minimumHeat)
    {
        ThrowIfDisposed();
        return _step.StageSettledField(this, minimumHeat);
    }

    internal ReadOnlySpan<uint> SettledTransport(uint tick) => _step.SettledTransport(this, tick);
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
        // The coordinator copies and validates these borrowed arrays before publishing a
        // snapshot. Reuse only the private GPU staging buffers, never returned snapshots.
        var readback = _snapshotReadback ??= new SnapshotReadback(Grid.CellCount);
        var buffers = readback.Buffers;
        _readCells.GetData(readback.CellWords);
        for (int cell = 0; cell < buffers.Cells.Length; cell++)
            buffers.Cells[cell] = checked((ushort)readback.CellWords[cell]);
        _readTransportFields.GetData(buffers.TransportFields);
        _materialFields.GetData(buffers.CompanionFields);
        _materialTargetIds.GetData(buffers.TargetIds);
        _materialHandoff!.Slots.GetData(buffers.SlotIds);
        return buffers;
    }

    private sealed class SnapshotReadback
    {
        internal readonly uint[] CellWords;
        internal readonly FireSimSnapshotBuffers Buffers;
        internal SnapshotReadback(int count)
        {
            CellWords = new uint[count];
            Buffers = new(new ushort[count], new uint[count], new uint[count], new uint[count], new uint[count]);
        }
    }
}
