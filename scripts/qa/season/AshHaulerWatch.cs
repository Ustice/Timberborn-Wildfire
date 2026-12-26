using System;
using System.IO;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterControlSystem;
using Timberborn.Effects;
using Timberborn.EnterableSystem;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.TimeSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.Beavers.Emergency;

namespace Wildfire.Research;

// Observe a real delivery before the carrying prototype has any ownership.
internal sealed class AshHaulerWatch(GoodCarrier carrier, Action<string> save, string mode)
{
    private enum Phase { Interrupt, Resume, Deliver }

    private Phase phase = mode switch
    {
        "injury-hauler" => Phase.Interrupt,
        "injury-hauler-reload" => Phase.Resume,
        "injury-delivery" => Phase.Deliver,
        _ => throw new InvalidDataException("Unknown hauler trial")
    };
    private long interruptedAt;

    public bool WaitForDelivery(SpeedManager speed, long revision)
    {
        if (phase == Phase.Deliver) return carrier.IsCarrying;
        // On reload the saved interruption is the starting point at revision zero.
        if (revision <= interruptedAt) return true;
        if (phase == Phase.Interrupt)
        {
            save("walking");
            interruptedAt = revision;
            Interrupt();
            save("injured");
            phase = Phase.Resume;
        }
        else
        {
            save("resumed");
            phase = Phase.Deliver;
        }
        speed.ChangeSpeed(1);
        return true;
    }

    private void Interrupt()
    {
        var worker = carrier.GetComponent<Worker>();
        var needs = carrier.GetComponent<NeedManager>();
        var manager = carrier.GetComponent<BehaviorManager>();
        var slots = carrier.GetComponent<GoodReserver>();
        var access = CarryEmergencyBehaviorAccess.CreateVerified();
        bool OwnsWalk() => access.IsNativeDelivery(manager, carrier.GetComponent<CarryRootBehavior>(),
            carrier.GetComponent<WalkToAccessibleExecutor>());
        if (!OwnsWalk() || carrier.GetComponent<Walker>().Stopped() ||
            carrier.GetComponent<Enterer>().IsInside || carrier.GetComponent<ControllableCharacter>().UnderControl ||
            carrier.GetComponent<WildfireCarryEmergencyExecutor>().Phase != CarryEmergencyPhase.Inactive)
            throw new InvalidDataException("Expected an outdoor native delivery");
        if (!worker.Employed || needs.AnyNeedIsInCriticalState() || !needs.HasNeed("Injury") ||
            needs.GetNeedPoints("Injury") != 0 || !carrier.IsCarrying || !slots.HasReservedCapacity ||
            slots.StockReservation.Inventory is not null ||
            !slots.CapacityReservation.GoodAmount.Equals(carrier.CarriedGood.GoodAmount))
            throw new InvalidDataException("Expected a healthy employed hauler with a booked load");

        var output = slots.CapacityReservation.Inventory;
        int Booked() => output.ReservedCapacity("ContaminatedAsh");
        if (Booked() != 1) throw new InvalidDataException("Expected one delivery slot");
        needs.ApplyEffect(new InstantEffect("Injury", -.25f, 1));
        if (needs.GetNeedPoints("Injury") != -.25f || !needs.AnyNeedIsInCriticalState() || worker.Employed)
            throw new InvalidDataException("Injury did not interrupt employment");
        if (!OwnsWalk() || !carrier.IsCarrying || Booked() != 1)
            throw new InvalidDataException("Lost the native walk, load or reservation inside the callback");
    }
}
