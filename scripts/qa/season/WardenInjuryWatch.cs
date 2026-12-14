using System.IO;
using Timberborn.Effects;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// SeasonObserver only. One controlled interruption on a disposable grove copy.
// Follow the same resident even if employment transfers to another worker.
internal sealed class WardenInjuryWatch
{
    private readonly bool enabled = File.Exists(Path.Combine(GroveDrill.Directory, "injure-warden"));
    private Worker subject;
    private long? started;
    private long previous;
    private bool captured;

    public void Observe(long tick, WardenStation station, Worker worker, WardenExecutor executor, WardenEquipment equipment)
    {
        if (!enabled || previous == tick) return;
        previous = tick;
        if (started == null)
        {
            if (executor?.Phase != WardenPhase.Approaching || !equipment.Loaded) return;
            subject = worker;
            var needs = subject.GetComponent<NeedManager>();
            if (!needs.HasNeed("Injury") || needs.GetNeedPoints("Injury") != 0 || needs.AnyNeedIsInCriticalState())
                throw new InvalidDataException("Expected healthy Warden");
            started = tick; // Never retry a callback which may already have mutated the need.
            Record(tick, "before", station);
            needs.ApplyEffect(new InstantEffect("Injury", -.25f, 1));
            Record(tick, "after", station);
            if (needs.GetNeedPoints("Injury") != -.25f || !needs.AnyNeedIsInCriticalState())
                throw new InvalidDataException("Native Injury did not become critical");
            return;
        }

        if (!subject) throw new InvalidDataException("Warden missing after injury");
        Record(tick, "follow", station);
        if (!captured && tick >= started.Value + 3)
        {
            captured = true;
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "injury.png"));
        }
    }

    private void Record(long tick, string stage, WardenStation station)
    {
        var needs = subject.GetComponent<NeedManager>();
        var equipment = subject.GetComponent<WardenEquipment>().Inventory;
        var executor = subject.GetComponent<WardenExecutor>();
        Debug.Log($"WARDEN_INJURY tick={tick} stage={stage} id={subject.GetComponent<EntityComponent>().EntityId} " +
            $"points={needs.GetNeedPoints("Injury"):R} critical={needs.AnyNeedIsInCriticalState()} " +
            $"employed={subject.Employed} assigned={subject.Employed && subject.Workplace == station.Workplace} " +
            $"phase={executor.Phase} reason={executor.ResponseReason} " +
            $"equipment={Water(equipment)} station={Water(station.Inventory)}");
    }

    private static string Water(Inventory inventory)
    {
        const string id = WardenEquipment.WaterId;
        int amount = inventory.AmountInStock(id);
        return $"{amount},{amount - inventory.UnreservedAmountInStock(id)},{inventory.ReservedCapacity(id)}";
    }
}
