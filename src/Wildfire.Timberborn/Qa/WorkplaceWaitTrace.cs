#if WILDFIRE_STEP_MESSAGES
using Timberborn.EntitySystem;
using UnityEngine;

// The two jobs have different reset rules. A fertilizer launch clears its
// previous wait. A gatherer reports only a change of reason.
namespace Wildfire.Timberborn.Ash
{
    public sealed partial class TimberbornFertileAshFieldWorkplaceBehavior
    {
        private string? _lastWait;

        partial void ReportRefusal(AshLaunch refusal) => ReportWait(refusal switch
        {
            AshLaunch.AlreadyActive => "already_active",
            AshLaunch.FieldNotReady => "field_not_ready",
            AshLaunch.ResourcesIndeterminate => "resources_indeterminate",
            AshLaunch.HandsOccupied => "hands_occupied",
            AshLaunch.ReservationOccupied => "reservation_occupied",
            AshLaunch.UnsafeRoute => "unsafe_route",
            AshLaunch.CapacityReservationFailed => "capacity_reservation_failed",
            AshLaunch.UnreachableTarget => "unreachable_target",
            _ => refusal.ToString()
        });

        partial void ReportWait(string reason)
        {
            if (_lastWait == reason) return;
            _lastWait = reason;
            Debug.Log($"wildfire_ash_harvest_wait workplace={GetComponent<EntityComponent>().EntityId:D} reason={reason}");
        }
    }
}

namespace Wildfire.Timberborn.Fertilizer
{
    public sealed partial class FertilizerDesignationWorkplaceBehavior
    {
        private string? _lastWait;

        partial void ReportWait(string? reason)
        {
            if (_lastWait == reason) return;
            _lastWait = reason;
            if (reason is not null)
                Debug.Log($"wildfire_fertilizer_wait workplace={GetComponent<EntityComponent>().EntityId:D} reason={reason}");
        }
    }
}
#endif
