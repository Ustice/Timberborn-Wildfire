using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private void CheckStorageTarget()
    {
        var target = tank.GetComponent<EntityComponent>().EntityId;
        Require(CoveredWithout(Guid.NewGuid()), "Tank missed for an unrelated fire");
        Require(!CoveredWithout(target), "Planned burn relied on its own tank");
        bell.Returns.TakeExisting(WardenEquipment.Bucket);
        Require(CoveredWithout(target), "Tank ignition hid a usable bell");
        bell.Returns.GiveExisting(WardenEquipment.Bucket);
    }

    private bool CoveredWithout(Guid target)
    {
        var coverage = new FireResponseCoverage();
        coverage.Bells.Add(bell);
        var plan = new PlannedBurn(new[] { new BurnSite(target, fire) }, 0, 0, 0, 0, 0, 0, default, false);
        var review = coverage.Review(ResponseBoard.Grid, plan);
        Require(review == plan || review == plan with { SitesWithoutBucketStorage = 1 },
            "Unexpected change outside the storage review");
        return review.SitesWithoutBucketStorage == 0;
    }

    // The home bell is full and the only tank has been set to accept nothing.
    private void CheckSpareBell(Workplace workplace)
    {
        var host = new GameObject("Second bell");
        var second = new FireBellStation(bell.Mobilization);
        var jobs = Empty<Workplace>();
        var pause = Empty<PausableBuilding>();
        var service = Empty<DistrictBuilding>();
        var access = Empty<Accessible>();
        var validator = Empty<Emptiable>();
        second.Returns = Empty<Inventory>();
        BindWithLookups(host, new[] { typeof(IInventoryValidator) }, Entity(null), service, second, jobs, pause,
            new TemplateSpec { TemplateName = "Wildfire.FireBell.Folktails" }, validator,
            new BlockableObject(), second.Returns, new Inventories(), access);
        var district = bell.GetComponent<DistrictBuilding>().District;
        Set(service, "<District>k__BackingField", district);
        Set(access, "_accesses", new List<Vector3> { new(2.5f, 1, .5f) });
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        Set(jobs, "_assignedWorkers", new List<Worker>());
        Set(second, "<Workplace>k__BackingField", jobs);
        Set(second, "<Access>k__BackingField", access);
        jobs.EnableComponent();
        validator.EnableComponent();
        access.EnableComponent();
        ConfigureStorage(second.Returns, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"),
            "Wildfire.BucketReturns", FireBellStation.BrigadeLimit);
        Set(second.Returns, "<PublicOutput>k__BackingField", true);
        second.Returns.Disable();
        second.OnEnterFinishedState();
        try
        {
            var crews = bell.Mobilization;
            void ExpectOverflow(bool available)
            {
                var destination = actor.FindReturnInventory(actor.ResponseOrigin, bell);
                Require(destination == (available ? second.Returns : null) &&
                    FireBellMobilization.HasBucketStorage(bell) == available &&
                    CoveredWithout(Guid.NewGuid()) == available, "Inconsistent second bell storage");
            }

            ExpectOverflow(true);
            Require(!CoveredWithout(second.GetComponent<EntityComponent>().EntityId),
                "A targeted second bell offered bucket storage");
            Set(pause, "<Paused>k__BackingField", true);
            ExpectOverflow(false);
            Set(pause, "<Paused>k__BackingField", false);
            Set(service, "<District>k__BackingField", Empty<DistrictCenter>());
            ExpectOverflow(false);
            Set(service, "<District>k__BackingField", district);
            second.Returns.GiveExisting(new GoodAmount("Water", FireBellStation.BrigadeLimit));
            ExpectOverflow(false);
            second.Returns.TakeExisting(WardenEquipment.Bucket);
            ExpectOverflow(true);
            bell.Returns.TakeExisting(WardenEquipment.Bucket);
            Require(actor.FindReturnInventory(actor.ResponseOrigin, bell) == bell.Returns, "Home bell lost priority");
            bell.Returns.GiveExisting(WardenEquipment.Bucket);

            Set(crews, "_nextRefresh", 0f);
            crews.UpdateSingleton();
            Require(crews.IsArmedAt(workplace), "No shore trip with room at a second bell");
            Set(validator, "<IsMarkedForEmptying>k__BackingField", true);
            ExpectOverflow(false);
            Require(!crews.TryOffer(workplace, actor) && !actor.HasReservations && bucket.IsEmpty &&
                second.Returns.AmountInStock("Water") == FireBellStation.BrigadeLimit - 1,
                "A stale overflow offer moved water or launched a worker");
        }
        finally
        {
            second.OnExitFinishedState();
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
