using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.Navigation;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.NeedSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Only exercise the invitation check. Both workers have the same employer,
// an open shift and real private inventories. No job is launched here.
internal sealed class VolunteerBench : IDisposable
{
    private readonly GameObject host = new("Volunteer");
    private readonly WorkRefuser refusal = Empty<WorkRefuser>();
    private readonly Inventory bucket = Empty<Inventory>();
    private readonly BorrowedDutyExecutor actor;

    private VolunteerBench(Workplace workplace, DistrictCenter district)
    {
        var worker = Empty<Worker>();
        var resources = new NativeResourceCoordinator();
        actor = new BorrowedDutyExecutor(new BorrowedDutyFixture(), null, resources, null, null, new FireBellRoster());
        var owner = Empty<EntityComponent>();
        SetState(owner, "_entityState", "Initialized");
        var citizen = Empty<Citizen>();
        Set(citizen, "<AssignedDistrict>k__BackingField", district);
        var hours = Empty<WorkerWorkingHours>();
        Set(hours, "_ignoreWorkingHours", true);
        var body = Empty<Character>();
        Set(body, "<Alive>k__BackingField", true);
        var mortal = Empty<Mortal>();
        Set(mortal, "_character", body);
        var needs = Empty<Needs>();
        Set(needs, "_needArray", Array.Empty<Need>());
        var manager = Empty<NeedManager>();
        Set(manager, "_needs", needs);
        var equipment = new WardenEquipment(resources);
        Bind(host, owner, worker, citizen, actor, refusal, hours, body, mortal, manager, bucket,
            new Inventories(), equipment, Empty<GoodCarrier>(), Empty<GoodReserver>(), Empty<BehaviorManager>(),
            new BorrowedDutyBehavior(resources, null, null), Empty<Walker>(), Empty<WalkerMover>(),
            Empty<WalkToPositionExecutor>(), Empty<Navigator>());
        ConfigureStorage(bucket, Goods("Water"), "Water", "Wildfire.WardenEquipment");
        equipment.InitializeInventory(bucket);
        Set(worker, "<Workplace>k__BackingField", workplace);
        worker.EnableComponent();
        actor.Awake();
    }

    internal static void Run()
    {
        var host = new GameObject("Volunteer workplace");
        try
        {
            var workplace = Empty<Workplace>();
            var building = Empty<DistrictBuilding>();
            var district = Empty<DistrictCenter>();
            Bind(host, workplace, building, district);
            Set(building, "<District>k__BackingField", district);
            using var first = new VolunteerBench(workplace, district);
            using var second = new VolunteerBench(workplace, district);
            var workers = new[] { first.actor, second.actor };
            BorrowedDutyExecutor Candidate() => workers.FirstOrDefault(w => w.CanReceiveWaterOffer(workplace));
            Require(Candidate() == first.actor, "Healthy worker skipped");
            first.bucket.GiveProduced(WardenEquipment.Bucket);
            Require(!first.actor.PrepareWaterOffer(workplace) && Candidate() == second.actor, "Retained water blocked a colleague");
            Set(second.refusal, "<RefusesWork>k__BackingField", true);
            Require(Candidate() == null, "Unavailable worker accepted");
            Require(first.bucket.AmountInStock("Water") == 1 && second.bucket.IsEmpty, "Offer changed water");
            first.bucket.TakeConsumed(WardenEquipment.Bucket);
            Require(Candidate() == first.actor, "Unloaded worker still blocked");
            Debug.Log("BENCH volunteer offer bypassed retained water and work refusal");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
    }
}
