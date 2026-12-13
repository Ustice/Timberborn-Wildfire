using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

internal sealed record LoadedDelivery(FireBellStation Bell, int Cell, Vector3 Approach, bool Rerouted);

public sealed partial class BorrowedDutyExecutor
{
    private static readonly PropertyKey<FireBellStation> BellKey = new("Bell");
    private static readonly PropertyKey<int> FireKey = new("FireCell");
    private static readonly PropertyKey<Vector3> ApproachKey = new("Approach");
    private static readonly PropertyKey<bool> ReroutedKey = new("Rerouted");
    private LoadedDelivery? _deliveryOnLoad;

    private bool CarryingToFire => _waterIntent && !_returnOnly && !CancellationRequested &&
        Phase is BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication;

    private void SaveDelivery(IObjectSaver state)
    {
        if (!CarryingToFire) return;
        var plan = _waterTrip is { Bell: { } bell } trip
            ? new LoadedDelivery(bell, trip.FireCell, trip.Approach, trip.Rerouted)
            : _deliveryOnLoad; // A second save can happen before the first owned tick.
        if (plan is null || !plan.Bell) return;
        state.Set(BellKey, plan.Bell, _references.Of<FireBellStation>());
        state.Set(FireKey, plan.Cell);
        state.Set(ApproachKey, plan.Approach);
        state.Set(ReroutedKey, plan.Rerouted);
    }

    private void LoadDelivery(IObjectLoader state)
    {
        _deliveryOnLoad = null;
        if (!CarryingToFire || !state.Has(BellKey)) return;
        state.GetObsoletable(BellKey, _references.Of<FireBellStation>(), out var bell);
        if (bell is not null)
            _deliveryOnLoad = new(bell, state.Get(FireKey), state.Get(ApproachKey), state.Get(ReroutedKey));
    }

    // The manager must still own the loaded executor. Old saves,
    // unavailable targets and cancelled jobs retain independent cargo recovery.
    private bool ResumeDelivery()
    {
        var plan = _deliveryOnLoad;
        _deliveryOnLoad = null;
        if (plan is null || !NativeExecutionOwned || !CarryingToFire || !plan.Bell || _donor is null || !_donor ||
            !_returnBehavior.RecoveryReady || _returnBehavior.ReturnDestination is not { } storage || !storage ||
            !BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory)) return false;
        var donor = _donor.GetComponent<FireBrigadeWorkplace>();
        if (!donor) return false;
        _waterTrip = plan.Bell.Mobilization.ResumeDelivery(this, donor, plan, storage);
        if (_waterTrip is null) return false;
        _waterRoutePending = Phase == BorrowedDutyPhase.ApproachingFire;
        if (_waterRoutePending) _movement.Stop();
        return true;
    }
}
