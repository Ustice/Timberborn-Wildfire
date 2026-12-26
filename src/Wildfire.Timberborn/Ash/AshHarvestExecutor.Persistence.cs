using Timberborn.EntitySystem;
using Timberborn.Persistence;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.Ash;

public sealed partial class AshHarvestExecutor
{
    private static readonly ComponentKey Key = new("Wildfire.AshHarvestExecutor");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<Workplace> WorkplaceKey = new("Workplace");
    private static readonly PropertyKey<int> GradeKey = new("AshContamination");
    private static readonly PropertyKey<int> CellKey = new("Cell");
    private static readonly PropertyKey<Vector3> TargetKey = new("Target");
    private bool _restored;

    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        _cargo.Validate();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)Phase);
        state.Set(HoursKey, _cycle.Hours);
        if (_workplace is not null && _workplace) state.Set(WorkplaceKey, _workplace, _references.Of<Workplace>());
        var pickup = _cycle.Pickup;
        if (pickup.Contamination != 0) state.Set(GradeKey, (int)pickup.Contamination);
        state.Set(CellKey, pickup.CellIndex);
        state.Set(TargetKey, _pickupPosition);
    }

    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        _cycle.Restore(state.Get(PhaseKey), state.Get(HoursKey));
        if (state.Has(WorkplaceKey)) state.GetObsoletable(WorkplaceKey, _references.Of<Workplace>(), out _workplace);
        _cycle.SelectDeposit(state.Get(CellKey), state.Has(GradeKey) ? state.Get(GradeKey) : 0);
        _pickupPosition = state.Get(TargetKey);
        _waitingForObservation = false;
        _restored = Phase != AshHarvestPhase.Idle;
        if (_cycle.HasCargo)
        {
            _cargo.BeginLoad();
            _recovery.ObserveLoad(this);
        }
        // Movement waits for the first owned tick.
    }

    // Only the first owned tick may relaunch a saved approach. A zero
    // receipt can end the pickup before the worker gets that tick.
    private bool ResumeAfterLoad()
    {
        if (!_restored) return false;
        CompleteCargoLoad();
        _restored = false;
        _cargo.Validate();
        _ownedWalk.Stop();
        _needsReturnRoute = _cycle.HasCargo;
        return true;
    }
}
