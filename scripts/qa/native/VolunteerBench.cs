using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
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

// The invitation and display checks use native workers and inventories.
// Stage the executor phases directly here. BucketWalkBench runs real trips.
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
            var donor = new FireBrigadeWorkplace(new FireBellRoster());
            BindWithLookups(host, new[] { typeof(FireBellStation) }, workplace, building, district, donor,
                new TemplateSpec { TemplateName = "Workshop.Folktails" });
            donor.Awake();
            donor.SetVolunteers(true);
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
            Set(second.refusal, "<RefusesWork>k__BackingField", false);
            CheckSavedPlaces(workplace, district);
            CheckWorkplace(donor, first, second);
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    // On load each trip holds its place before the first worker tick.
    // A fourth carrier must wait even when the other buckets are empty.
    private static void CheckSavedPlaces(Workplace donor, DistrictCenter district)
    {
        var dispatch = new FireBellMobilization(new FireBellRoster(), null, null, null, null,
            new NativeResourceCoordinator());
        var bell = new FireBellStation(dispatch);
        var other = new FireBellStation(dispatch);
        var home = new GameObject("Saved Fire Bell");
        var neighbor = new GameObject("Neighboring Fire Bell");
        try
        {
            Bind(home, bell);
            Bind(neighbor, other);
            using var first = new VolunteerBench(donor, district);
            using var second = new VolunteerBench(donor, district);
            using var third = new VolunteerBench(donor, district);
            using var extra = new VolunteerBench(donor, district);
            first.StageSavedReturn(donor, bell);
            second.StageSavedReturn(donor, bell);
            third.StageSavedReturn(donor, bell);
            extra.bucket.GiveProduced(WardenEquipment.Bucket);
            extra.StageSavedReturn(donor, bell);
            dispatch.HoldPlace(first.actor, other);
            dispatch.UpdateSingleton();
            var selected = dispatch.Crew.FindVolunteer(bell);
            Require(selected != null && selected != extra.actor && dispatch.Crew.FindVolunteer(other) == null,
                "Saved worker changed bells or a full bucket bypassed the crew limit");
            second.Stop();
            dispatch.UpdateSingleton();
            extra.actor.PostInitializeEntity();
            Require(dispatch.Crew.FindVolunteer(bell) == extra.actor && extra.bucket.AmountInStock("Water") == 1,
                "Native release failed to free a brigade place without moving water");
            Debug.Log("BENCH three returning workers held their bell until one native release");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(home);
            UnityEngine.Object.DestroyImmediate(neighbor);
        }
    }

    private void StageSavedReturn(Workplace donor, FireBellStation station)
    {
        Stage(donor, BorrowedDutyPhase.Returning);
        Set(actor, "_restored", true);
        Set(actor, "_returningBell", station);
        actor.PostInitializeEntity();
    }

    // Keep a real brigade bucket on the way home while the
    // post changes state. Reuse the panel's own mobilization service.
    internal static void DuringReturn(FireBellStation station, DistrictCenter center, Action inspect, BlockedThrow? turnback = null)
    {
        var donor = Empty<Workplace>();
        var shop = new GameObject("Volunteer workshop");
        try
        {
            Bind(shop, donor);
            using var runner = new VolunteerBench(donor, center);
            runner.StageSavedReturn(donor, station);
            if (turnback.HasValue)
            {
                var recovery = runner.actor.GetComponent<BorrowedDutyBehavior>();
                runner.bucket.GiveProduced(WardenEquipment.Bucket);
                Set(recovery, "<ReturnAssigned>k__BackingField", true);
                recovery.Turnback = turnback;
            }
            try { inspect(); }
            finally
            {
                runner.Stop();
                station.Mobilization.UpdateSingleton();
            }
            Require(runner.bucket.AmountInStock("Water") == (turnback.HasValue ? 1 : 0), "Reading the bell changed a bucket");
        }
        finally { UnityEngine.Object.DestroyImmediate(shop); }
    }

    private static void CheckWorkplace(FireBrigadeWorkplace donor, VolunteerBench first, VolunteerBench second)
    {
        var workplace = donor.Workplace;
        var colleague = second.actor.GetComponent<Worker>();
        Set(workplace, "_assignedWorkers", new List<Worker> { first.actor.GetComponent<Worker>(), colleague });
        void Expect(int count, BorrowedDutyExecutor expected)
        {
            var (away, volunteer) = donor.ObserveVolunteers();
            Require(away == count && ReferenceEquals(volunteer, expected), $"Incorrect workplace crew, expected {count}, got {away}");
        }

        Expect(0, null);
        first.Stage(workplace, BorrowedDutyPhase.FetchingWater);
        Expect(1, first.actor);
        second.bucket.GiveProduced(WardenEquipment.Bucket);
        second.Stage(workplace, BorrowedDutyPhase.ApproachingFire);
        Expect(2, second.actor);
        // Membership and worker assignment need not update together.
        var next = Empty<Workplace>();
        var other = new GameObject("Different employer");
        other.transform.SetParent(second.host.transform);
        Bind(other, next);
        Set(colleague, "<Workplace>k__BackingField", next);
        Expect(1, first.actor);
        Require(second.actor.DutyFor(next) == BucketDuty.None, "New workplace inherited the old trip");
        second.Stage(next, BorrowedDutyPhase.ApproachingFire);
        donor.SetVolunteers(false);
        Require(first.actor.CancellationRequested && !second.actor.CancellationRequested,
            "A stale roster recalled another workplace's volunteer");
        donor.SetVolunteers(true);
        first.Stage(workplace, BorrowedDutyPhase.FetchingWater);
        Set(colleague, "<Workplace>k__BackingField", workplace);
        second.Stage(workplace, BorrowedDutyPhase.Returning);
        Expect(2, first.actor);
        donor.SetVolunteers(false);
        Require(first.actor.CancellationRequested && second.actor.CancellationRequested, "Revocation missed a trip");
        first.Stop();
        Expect(1, second.actor);
        second.Stop();
        Expect(0, null);
        Require(first.bucket.IsEmpty && second.bucket.AmountInStock("Water") == 1, "Inspecting the crew moved water");
        Debug.Log("BENCH workplace crew followed duty, reassignment, cancellation and executor release");
    }

    private void Stage(Workplace workplace, BorrowedDutyPhase phase)
    {
        var progress = new BorrowedDutyProgress();
        progress.Restore((int)phase, .25f, false);
        Set(actor, "_progress", progress);
        Set(actor, "_donor", workplace);
        Set(actor, "_waterIntent", true);
        Set(actor.GetComponent<BehaviorManager>(), "_runningExecutor", actor);
    }

    private void Stop() => Set(actor.GetComponent<BehaviorManager>(), "_runningExecutor", null);

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
    }
}
