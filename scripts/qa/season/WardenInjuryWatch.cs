using System;
using System.IO;
using Wildfire.Timberborn.FireBell;
using Timberborn.Effects;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// SeasonObserver only. One controlled interruption on a disposable grove copy.
// Follow the same resident even if employment transfers to another worker.
internal sealed class WardenInjuryWatch(CameraService camera, WardenRouteWatch route)
{
    private static readonly string ModeFile = Path.Combine(GroveDrill.Directory, "injure-warden");
    private readonly WardenPhase? atPhase = !File.Exists(ModeFile) ? null : File.ReadAllText(ModeFile) switch
    {
        "approaching" => WardenPhase.Approaching,
        "applying" => WardenPhase.Applying,
        _ => throw new InvalidDataException("Unknown injury timing")
    };
    private Worker subject;
    private bool recovering;
    private long? started;
    private long previous;
    private bool captured;

    public void Resume(EntityRegistry entities)
    {
        var path = Path.Combine(GroveDrill.Directory, "follow-warden");
        if (!File.Exists(path)) return;
        if (atPhase.HasValue) throw new InvalidDataException("Cannot repeat an injury on reload");
        subject = entities.GetEntity(Guid.Parse(File.ReadAllText(path))).GetComponent<Worker>();
        recovering = true;
    }

    public void Observe(long tick, WardenStation station, Worker worker, WardenExecutor executor, WardenEquipment equipment)
    {
        if ((!atPhase.HasValue && !recovering) || previous == tick) return;
        previous = tick;
        if (recovering)
        {
            if (!subject) throw new InvalidDataException("Missing recovering Warden");
            Record(tick, "reload", station);
            if (!captured && subject.GetComponent<BorrowedDutyExecutor>().Phase == BorrowedDutyPhase.Returning)
            {
                captured = true;
                camera.RestoreState(new CameraState(subject.Transform.position, -2.1f, 5, 36));
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "water-return.png"));
            }
            return;
        }
        if (started == null)
        {
            if (executor?.Phase != atPhase || !equipment.Loaded) return;
            subject = worker;
            var needs = subject.GetComponent<NeedManager>();
            if (!needs.HasNeed("Injury") || needs.GetNeedPoints("Injury") != 0 || needs.AnyNeedIsInCriticalState())
                throw new InvalidDataException("Expected healthy Warden");
            started = tick; // Never retry a callback which may already have mutated the need.
            route.Follow(subject, tick);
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
            $"recovery={subject.GetComponent<BorrowedDutyExecutor>().Phase} " +
            $"equipment={Water(equipment)} station={Water(station.Inventory)}");
    }

    private static string Water(Inventory inventory)
    {
        const string id = WardenEquipment.WaterId;
        int amount = inventory.AmountInStock(id);
        return $"{amount},{amount - inventory.UnreservedAmountInStock(id)},{inventory.ReservedCapacity(id)}";
    }
}
