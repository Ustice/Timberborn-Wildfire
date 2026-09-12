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
    private int _attempts, _parallelDeferrals, _candidateChecks, _prepared;

    string INativeAshWashoutProducer.DescribeState() =>
        $"automatic_washout=registered attempts={_attempts} parallel_deferrals={_parallelDeferrals} candidate_checks={_candidateChecks} prepared={_prepared}";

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

    public void Load() => _resources.Register(this);
    public void Tick() => _runtime.FlushNativeBoundaryFireUpdates();

    public void Unload()
    {
        _resources.Unregister(this);
        _taint = null;
        _lastCell = -1;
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
                prepared(receipt.Contamination == 0 ? (byte)0 : receipt.Removed);
                _lastCell = candidate.CellIndex;
                _runtime.RecordAshWashout(receipt, candidates.Length);
            };
            return true;
        }
        return false;
    }
}
