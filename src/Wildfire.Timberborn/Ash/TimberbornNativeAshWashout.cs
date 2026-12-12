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
public sealed class TimberbornNativeAshWashout : INativeAshWashoutProducer, ILoadableSingleton, IUnloadableSingleton,
    ITickableSingleton, ILateTickable
{
    internal const float ContaminationVolumePerAshUnit = .02f;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;
    private readonly NativeResourceCoordinator _resources;
    private readonly Func<TimberbornNativeWaterTaint> _create;
    private TimberbornNativeWaterTaint? _taint;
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
            foreach (var candidate in _runtime.ReadAshWashoutCandidates())
            {
                var (x, y, z) = grid.FromIndex(candidate.CellIndex);
                if (_water.CellIsUnderwater(new Vector3Int(x, y, z))) return true;
            }
            return false;
        }
    }

    public TimberbornNativeAshWashout(TimberbornFireRuntime runtime, IThreadSafeWaterMap water,
        MapIndexService indices, ITickableSingletonService ticks, NativeResourceCoordinator resources)
    {
        _runtime = runtime; _water = water; _ticks = ticks; _resources = resources;
        _create = () => new(water, indices, ticks, resources);
    }

    public void Load()
    {
        // Decline unsupported builds before offering an ash removal. Discovering a mismatch
        // inside dispatch can invalidate the entire world's resource transaction.
        if (TimberbornNativeWaterTaint.Supported) _resources.Register(this);
        else Debug.LogWarning("Wildfire: ash washout disabled for unrecognized water assemblies. Ash will remain in the field.");
    }
    public void Tick() => _runtime.FlushNativeBoundaryFireUpdates();

    public void Unload()
    {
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
        var candidates = _runtime.ReadAshWashoutCandidates().OrderBy(candidate => candidate.CellIndex).ToArray();
        foreach (var candidate in candidates.Where(c => c.CellIndex > _lastCell).Concat(candidates.Where(c => c.CellIndex <= _lastCell)))
        {
            _candidateChecks++;
            var (x, y, z) = grid.FromIndex(candidate.CellIndex);
            var coordinates = new Vector3Int(x, y, z);
            if (!_water.CellIsUnderwater(coordinates)) continue;
            var prepared = (_taint ??= _create()).PrepareUnitsDuringScope(coordinates,
                ContaminationVolumePerAshUnit, candidate.Requested);
            input = candidate;
            _prepared++;
            commit = receipt =>
            {
                float volume = prepared(receipt.Contamination == 0 ? (byte)0 : receipt.Removed);
                _lastCell = candidate.CellIndex;
                _runtime.RecordAshWashout(receipt, candidates.Length);
                _removed += receipt.Removed;
                _taintVolume += volume;
            };
            return true;
        }
        return false;
    }
}
