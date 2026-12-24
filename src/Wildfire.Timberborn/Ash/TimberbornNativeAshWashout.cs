using Timberborn.Localization;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.MapIndexSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

/// <summary>One receipted liquid washout competes fairly for an ordinary fire dispatch.</summary>
public sealed class TimberbornNativeAshWashout : INativeAshWashoutProducer, ILoadableSingleton, IUnloadableSingleton, ISaveableSingleton
{
    internal const float ContaminationVolumePerAshUnit = .02f;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;
    private readonly NativeResourceCoordinator _resources;
    private readonly Func<TimberbornNativeWaterTaint> _create;
    private TimberbornNativeWaterTaint? _taint;
    private readonly ILoc _loc;
    private AshRunoffWarning _warning = new();
    private static readonly SingletonKey Key = new("WildfireAshWashout");
    private static readonly PropertyKey<int> Cursor = new("LastCell");
    private static readonly PropertyKey<int> LastDose = new("LastDoseTick");
    private readonly ISingletonLoader _loader;
    private int _lastCell = -1;
    private int _removed;
    private float _taintVolume;
    private int _attempts, _parallelDeferrals, _candidateChecks, _prepared;

    string INativeAshWashoutProducer.DescribeState() =>
        $"automatic_washout=registered attempts={_attempts} parallel_deferrals={_parallelDeferrals} candidate_checks={_candidateChecks} prepared={_prepared} removed={_removed} taint_volume={_taintVolume}";

    bool INativeAshWashoutProducer.RequiresSettledWindow
    {
        get
        {
            if (_ticks.ParalleTicklIsFinished || _runtime.InitializedGrid is not { } grid) return false;
            var candidates = _runtime.ReadAshWashoutCandidates();
            for (int i = 0; i < candidates.Count; i++)
            {
                var (x, y, z) = grid.FromIndex(candidates[i].CellIndex);
                if (_water.CellIsUnderwater(new Vector3Int(x, y, z))) return true;
            }
            return false;
        }
    }

    public TimberbornNativeAshWashout(TimberbornFireRuntime runtime, IThreadSafeWaterMap water,
        MapIndexService indices, ITickableSingletonService ticks, NativeResourceCoordinator resources, ILoc loc, ISingletonLoader loader)
    {
        _runtime = runtime; _water = water; _ticks = ticks; _resources = resources;
        _loc = loc;
        _loader = loader;
        _create = () => new(water, indices, ticks, resources);
    }

    public void Save(ISingletonSaver saver)
    {
        // The next eligible cell depends on the previous accepted receipt.
        // Persist ordering and warning suppression, never a pending payment.
        if (_lastCell < 0) return;
        var saved = saver.GetSingleton(Key);
        saved.Set(Cursor, _lastCell);
        if (_warning.LastDoseTick is { } tick) saved.Set(LastDose, unchecked((int)tick));
    }

    public void Load()
    {
        if (_loader.TryGetSingleton(Key, out var saved) && saved.Has(Cursor))
        {
            _lastCell = Math.Max(-1, saved.Get(Cursor));
            if (saved.Has(LastDose)) _warning = new(unchecked((uint)saved.Get(LastDose)));
        }
        // Decline unsupported builds before offering an ash removal. Discovering a mismatch
        // inside dispatch can invalidate the entire world's resource transaction.
        if (TimberbornNativeWaterTaint.Supported)
        {
            _resources.Register(this);
            _runtime.CompletedFireTick += Complete;
        }
        else Debug.LogWarning("Wildfire: ash washout disabled for unrecognized water assemblies. Ash will remain in the field.");
    }

    private void Complete(GpuFireStepResult step)
    {
        if (_warning.Complete(step.Tick) is not { } cell) return;
        // UI failures must never invalidate an already applied water change.
        try { _runtime.PublishRunoff(cell, _loc.T("Wildfire.Ash.Runoff")); }
        catch (Exception e) { Debug.LogWarning($"Wildfire: runoff notification failed. {e.Message}"); }
    }

    public void Unload()
    {
        _runtime.CompletedFireTick -= Complete;
        _warning = new();
        _resources.Unregister(this);
        _taint = null;
        _lastCell = -1;
        _removed = 0;
        _taintVolume = 0;
        _attempts = _parallelDeferrals = _candidateChecks = _prepared = 0;
    }

    bool INativeAshWashoutProducer.TryPrepareWashout(out FireSimAshWashoutInput input,
        out Action<FireSimAshWashoutReceipt> commit)
    {
        input = default;
        commit = null!;
        _attempts++;
        // No forced native barrier or additional fire step. A later ordinary dispatch can retry.
        if (_ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished)
        {
            _parallelDeferrals++;
            return false;
        }
        if (_runtime.InitializedGrid is not { } grid) return false;
        var candidates = _runtime.ReadAshWashoutCandidates();
        int count = candidates.Count;
        int index = FirstAfter(candidates, _lastCell);
        for (int checkedCells = 0; checkedCells < count; checkedCells++)
        {
            if (index == count) index = 0;
            var candidate = candidates[index++];
            _candidateChecks++;
            var (x, y, z) = grid.FromIndex(candidate.CellIndex);
            var coordinates = new Vector3Int(x, y, z);
            if (!_water.CellIsUnderwater(coordinates)) continue;
            var prepared = (_taint ??= _create()).PrepareUnitsDuringScope(coordinates,
                ContaminationVolumePerAshUnit, candidate.Requested);
            input = candidate;
            _prepared++;
            commit = CommitWashout(candidate.CellIndex, count, prepared);
            return true;
        }
        return false;
    }

    // Upper bound also handles a cursor whose deposit was removed since the last receipt.
    private static int FirstAfter(IReadOnlyList<FireSimAshWashoutInput> candidates, int cell)
    {
        int left = 0, right = candidates.Count;
        while (left < right)
        {
            int mid = left + (right - left) / 2;
            if (candidates[mid].CellIndex <= cell) left = mid + 1;
            else right = mid;
        }
        return left;
    }

    // Only the wet candidate needs a callback. Do not retain a view into a later field.
    private Action<FireSimAshWashoutReceipt> CommitWashout(int cell, int count, Func<byte, float> prepared) =>
        receipt =>
        {
            float volume = prepared(receipt.Contamination == 0 ? (byte)0 : receipt.Removed);
            _lastCell = cell;
            _runtime.RecordAshWashout(_warning.Record(receipt, count, volume));
            _removed += receipt.Removed;
            _taintVolume += volume;
#if WILDFIRE_STAGE_TRACE
            if (receipt.Removed > 0)
                _runtime.StageLog.Info(FormattableString.Invariant($"wildfire_ash_washout cell={receipt.CellIndex} units={receipt.Removed} band={receipt.Contamination} volume={volume:R}"));
#endif
        };
}
