using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.Carrying;
using Timberborn.Buildings;
using Timberborn.EnterableSystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireResponse;

internal static class ResponseWorkplace
{
    // A road at the entrance may itself be cut off from the district.
    // Use actual membership for player feedback, never the placement preview.
    internal static bool HasDistrict(Workplace workplace) =>
        workplace.GetComponent<DistrictBuilding>()?.District != null;

    // A fire block can dismiss the crew without disabling the Workplace.
    // Both response posts have a native blocker. Donor jobs have their own rules.
    internal static bool PostAvailable(Workplace workplace) =>
        Available(workplace) && workplace.GetComponent<BlockableObject>().IsUnblocked;

    // Workers can have different hours in the same district. A shift
    // establishes who is due at the post. Arrival is a separate check.
    internal static bool OnShiftAt(Worker worker, Workplace post) =>
        worker.Employed && ReferenceEquals(worker.Workplace, post) &&
        worker.GetComponent<WorkerWorkingHours>().AreWorkingHours;

    internal static bool InsidePost(Worker worker, Workplace post) =>
        ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, post.GetComponent<Enterable>());

    internal static bool CanFetchSupplies(BehaviorAgent agent, Inventory destination)
    {
        // Both posts supply the destination. Honor the same emptying
        // check as the district's hauler picker before selecting a source.
        return destination.GetComponent<IInventoryValidator>().ValidInventory && FreeToWalk(agent);
    }

    internal static bool FreeToWalk(BehaviorAgent agent) =>
        FreeToWalk(agent.GetComponent<GoodCarrier>(), agent.GetComponent<GoodReserver>());

    internal static bool FreeToWalk(GoodCarrier carrier, GoodReserver reserver) =>
        !carrier.IsCarrying && !WorkerReservations.HasAny(reserver);

    // Enabled can remain true after pausing, including on the first tick
    // after a reload. A workplace without a pause control can still serve.
    internal static bool Available(Workplace workplace) =>
        workplace && workplace.Enabled && workplace.GetComponent<PausableBuilding>() is not { Paused: true };
}
