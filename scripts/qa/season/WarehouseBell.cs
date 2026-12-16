using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal static class WarehouseBell
{
    internal static bool Enabled(string mode) => mode is "paper-watch" or "paper-staff" or "paper-isolated";

    // Both doors pass the native placement check. Only the eastern one belongs to the district.
    internal static Vector3Int Door(string mode) => mode == "paper-isolated" ? new(85, 72, 5) : new(95, 63, 5);

    internal static BellWaterLedger Prepare(EntityRegistry entities, FireBellStation bell)
    {
        // Free one job, never assign an individual or change their position.
        var hauling = entities.Entities.Single(e =>
            e.GetComponent<TemplateSpec>()?.TemplateName == "HaulingPost.Folktails" &&
            e.GetComponent<BlockObject>().Coordinates == new Vector3Int(83, 67, 5)).GetComponent<Workplace>();
        if (hauling.NumberOfAssignedWorkers != 5 || hauling.DesiredWorkers != 5)
            throw new InvalidDataException("Expected the five-hauler post");
        hauling.DecreaseDesiredWorkers();
        typeof(FireBellStation).GetProperty("AllowTankWater", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(bell, true);
        var ledger = new BellWaterLedger();
        foreach (var entity in entities.Entities)
        {
            if (entity.GetComponent<BorrowedDutyExecutor>() is { } worker) ledger.Volunteer(worker);
            if (entity.GetComponent<TemplateSpec>()?.TemplateName is "LargeTank.Folktails" or "SmallTank.Folktails")
                ledger.Tank(entity.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile"));
        }
        return ledger;
    }

    internal static string Connection(FireBellStation bell)
    {
        var link = bell.GetComponent<DistrictBuilding>();
        var door = bell.GetComponent<BlockObject>().PositionedEntrance.Coordinates;
        return $"district={link.District != null} instant={link.InstantDistrict != null} operational={bell.Operational} " +
            $"door={door} entrance={bell.Access.Accesses.FirstOrDefault()} unblocked={bell.Access.UnblockedSingleAccess}";
    }
}
