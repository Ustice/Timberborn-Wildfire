using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.FireResponse;

public sealed partial class WardenExecutor
{
    private static readonly ComponentKey Key = new("Wildfire.WardenExecutor");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<WardenStation> StationKey = new("Station");
    private static readonly PropertyKey<int> CellKey = new("Cell");
    private static readonly PropertyKey<Vector3> ApproachKey = new("Approach");
    private static readonly PropertyKey<Vector3> DestinationKey = new("Destination");

    public void Save(IEntitySaver saver)
    {
        _delivery.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)Phase);
        state.Set(HoursKey, _sortie.HoursInPhase);
        if (_station is not null && _station) state.Set(StationKey, _station, _references.Of<WardenStation>());
        state.Set(CellKey, _target.CellIndex);
        state.Set(ApproachKey, _target.Approach);
        state.Set(DestinationKey, _route.End);
    }

    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        AppliedAt = null;
        _approaches = null;
        _sortie.Restore(state.Get(PhaseKey), state.Get(HoursKey));
        if (Phase == WardenPhase.Idle) return; // Never stop or pause somebody else's saved walk.
        if (state.Has(StationKey)) state.GetObsoletable(StationKey, _references.Of<WardenStation>(), out _station);
        _target = new WardenTarget(state.Get(CellKey), state.Get(ApproachKey));
        _route = new(-1, state.Get(DestinationKey), null);
    }
}
