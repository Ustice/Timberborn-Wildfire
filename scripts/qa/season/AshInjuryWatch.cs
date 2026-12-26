using System;
using System.IO;
using System.Linq;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.Effects;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

// One flag can have two reservations when a former gatherer is still carrying ash.
// Interrupt each worker once, on opposite sides of the collection receipt.
internal sealed class AshInjuryWatch(Inventory output, Action<string> save)
{
    private AshHarvestExecutor replacement;

    public static AshInjuryWatch Start(AshHarvestExecutor carrier, Action<string> checkpoint)
    {
        var slot = carrier.GetComponent<GoodReserver>().CapacityReservation;
        var watch = new AshInjuryWatch(slot.Inventory, checkpoint);
        watch.Interrupt(carrier, loaded: true);
        checkpoint("injured");
        return watch;
    }

    public bool WaitForRelease(SpeedManager speed)
    {
        if (replacement is null)
        {
            var worker = output.GetComponent<Workplace>().AssignedWorkers.SingleOrDefault();
            if (!worker) return true;
            var outbound = worker.GetComponent<AshHarvestExecutor>();
            if (outbound.Phase != AshHarvestPhase.Approaching) return true;
            save("overlap");
            replacement = outbound;
            Interrupt(replacement, loaded: false);
            save("interrupted");
            speed.ChangeSpeed(1);
            return true;
        }
        if (replacement.Phase != AshHarvestPhase.Idle) return true;
        if (output.ReservedCapacity("ContaminatedAsh") != 1)
            throw new InvalidDataException("Expected only the original gatherer’s slot after cancellation");
        save("released");
        speed.ChangeSpeed(1);
        return false;
    }

    private void Interrupt(AshHarvestExecutor actor, bool loaded)
    {
        var needs = actor.GetComponent<NeedManager>();
        var slot = actor.GetComponent<GoodReserver>().CapacityReservation;
        if (!output || !ReferenceEquals(slot.Inventory, output) ||
            output.ReservedCapacity("ContaminatedAsh") != (loaded ? 1 : 2))
            throw new InvalidDataException("Missing reserved capacity at the flag");
        if (!actor.GetComponent<Worker>().Employed || actor.GetComponent<GoodCarrier>().IsCarrying != loaded ||
            !actor.GetComponent<BehaviorManager>().IsRunningExecutor<AshHarvestExecutor>() ||
            actor.Phase != (loaded ? AshHarvestPhase.Returning : AshHarvestPhase.Approaching) ||
            !needs.HasNeed("Injury") || needs.GetNeedPoints("Injury") != 0 || needs.AnyNeedIsInCriticalState())
            throw new InvalidDataException("Expected a healthy gatherer with a reserved flag slot");

        needs.ApplyEffect(new InstantEffect("Injury", -.25f, 1));
        if (needs.GetNeedPoints("Injury") != -.25f || !needs.AnyNeedIsInCriticalState() || actor.GetComponent<Worker>().Employed)
            throw new InvalidDataException("Injury did not interrupt employment");
    }
}
