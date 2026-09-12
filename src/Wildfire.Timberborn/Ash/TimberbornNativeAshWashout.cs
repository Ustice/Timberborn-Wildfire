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
public sealed class TimberbornNativeAshWashout : INativeAshWashoutProducer, ILoadableSingleton, IUnloadableSingleton
{
    internal const float ContaminationVolumePerAshUnit = .02f;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;
    private readonly NativeResourceCoordinator _resources;
    private readonly Func<TimberbornNativeWaterTaint> _create;
    private TimberbornNativeWaterTaint? _taint;
    private int _lastCell = -1;

    public TimberbornNativeAshWashout(TimberbornFireRuntime runtime, IThreadSafeWaterMap water,
        MapIndexService indices, ITickableSingletonService ticks, NativeResourceCoordinator resources)
    {
        _runtime = runtime; _water = water; _ticks = ticks; _resources = resources;
        _create = () => new(water, indices, ticks, resources);
    }

    public void Load() => _resources.Register(this);

    public void Unload()
    {
        _resources.Unregister(this);
        _taint = null;
        _lastCell = -1;
    }

    bool INativeAshWashoutProducer.TryPrepareWashout(out FireSimAshWashoutInput input,
        out Action<FireSimAshWashoutReceipt> commit)
    {
        input = default;
        commit = null!;
        // No forced native barrier or additional fire step. A later ordinary dispatch can retry.
        if (_ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished || _runtime.InitializedGrid is not { } grid)
            return false;
        var candidates = _runtime.ReadAshWashoutCandidates().OrderBy(candidate => candidate.CellIndex).ToArray();
        foreach (var candidate in candidates.Where(c => c.CellIndex > _lastCell).Concat(candidates.Where(c => c.CellIndex <= _lastCell)))
        {
            var (x, y, z) = grid.FromIndex(candidate.CellIndex);
            var coordinates = new Vector3Int(x, y, z);
            if (!_water.CellIsUnderwater(coordinates)) continue;
            var prepared = (_taint ??= _create()).PrepareUnitsDuringScope(coordinates,
                ContaminationVolumePerAshUnit, candidate.Requested);
            input = candidate;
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
