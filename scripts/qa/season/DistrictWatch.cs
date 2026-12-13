using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Wildfire.Timberborn.Beavers.Emergency;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// A prepared district pays for a keeper through the ordinary job scheduler.
// No worker picks, forced trips, inventory changes or fire commands.
public sealed class DistrictWatch(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, EntityRegistry entities, EntityService service, FireBellMobilization response, ILoc loc,
    ITerrainService terrain, IBlockService blocks, IThreadSafeWaterMap water, IWaterService liquid)
{
    private FireBellStation bell;
    private WardenStation station;
    private FireBrigadeWorkplace[] donors;
    private string previous;
    private bool initialized;

    // Capture the log yield a lumberjack sees. Declared wood, fire fuel and
    // current native yield can differ, particularly for disabled saplings.
    public void ObserveTimber(string path)
    {
        using var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out Cuttable tree) || tree.Yielder.YielderSpec.Yield.Id != "Log") continue;
            var yield = tree.Yielder;
            writer.WriteLine($"{entity.EntityId:D},{yield.Enabled},{yield.IsYieldRemoved},{yield.Yield.Amount},{yield.YielderSpec.Yield.Amount}");
        }
    }

    // Paired test on the disposable day-80 colony. Reproduce an already dug
    // one-tile basin at the foot of the hill before workers can accept offers.
    private void PreparePond(string mode)
    {
        if (mode is not ("empty" or "filled" or "stairs" or "stairs-empty" or "path" or "path-empty")) throw new InvalidDataException("Unknown basin preparation");
        var floor = mode is "path" or "path-empty" ? new Vector3Int(37, 20, 3) : new Vector3Int(32, 27, 2);
        var surface = floor + Vector3Int.forward;
        if (!terrain.OnGround(surface) || blocks.AnyObjectAt(surface) || water.CellIsUnderwater(surface))
            throw new InvalidDataException($"Pond site {surface} ground={terrain.OnGround(surface)} occupied={blocks.AnyObjectAt(surface)} wet={water.CellIsUnderwater(surface)}");
        foreach (var offset in new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down })
        {
            var bank = surface + offset;
            var building = blocks.GetFirstObjectWithComponentAt<BuildingAccessible>(bank);
            Debug.Log($"BANK x={bank.x} y={bank.y} z={bank.z} ground={terrain.OnGround(bank)} building={(building ? building.GetComponent<TemplateSpec>().TemplateName : "-")}");
        }
        terrain.UnsetTerrain(new HashSet<Vector3Int> { floor });
        if (!terrain.OnGround(floor)) throw new InvalidDataException("Basin floor missing");
        if (mode is "filled" or "stairs" or "path") liquid.AddCleanWater(floor, .9f);
        if (mode is "stairs" or "stairs-empty") AddStairs();
        Debug.Log($"DISTRICT pond={mode} x={floor.x} y={floor.y} z={floor.z}");
    }

    private void AddStairs()
    {
        var blueprint = templates.GetTemplate("Stairs.Folktails").Blueprint;
        var spec = blueprint.Specs.OfType<BlockObjectSpec>().Single();
        var position = new Vector3Int(32, 29, 3);
        // Native stairs point downhill along local +Y. Face that exit west.
        var rotation = new[] { Orientation.Cw90, Orientation.Cw270 }
            .Single(value => value.Transform(Vector3Int.up) == Vector3Int.left);
        var placement = new Placement(position, rotation, default);
        if (!validator.BlocksValid(spec, placement) || !terrain.OnGround(position + Vector3Int.left) ||
            !terrain.OnGround(position + Vector3Int.right + Vector3Int.forward))
            throw new InvalidDataException("Stairs require a clear site and both landings");
        construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
        Debug.Log($"DISTRICT stairs={rotation}");
    }

    // The pinned Iron Teeth copy has no free 3×3 site near the grove.
    // Trade exactly nine kohlrabi for a completed station on the same road.
    private void ClearStationSite()
    {
        var crops = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.Positioned && !b.IsPreview && b.GetComponent<TemplateSpec>().TemplateName == "Kohlrabi")
            .Where(b => b.Coordinates.x is >= 65 and <= 67 && b.Coordinates.y is >= 65 and <= 67 && b.Coordinates.z == 16)
            .ToArray();
        if (crops.Select(b => b.Coordinates).Distinct().Count() != 9 || crops.Length != 9)
            throw new InvalidDataException("Expected the complete kohlrabi patch");
        foreach (var crop in crops) service.Delete(crop);
        Debug.Log("DISTRICT cleared=9 template=Kohlrabi");
    }

    public void Prepare(string choice)
    {
        var pond = Path.Combine(GroveDrill.Directory, "pond");
        if (File.Exists(pond)) PreparePond(File.ReadAllText(pond));
        if (choice == "return")
        {
            station = entities.Entities.Select(e => e.GetComponent<WardenStation>()).Single(s => s);
            initialized = true;
            return;
        }
        if (choice == "station")
        {
            var blueprint = templates.GetTemplate("Wildfire.WardenStation.IronTeeth").Blueprint;
            ClearStationSite();
            var orchard = new Vector3Int(66, 64, 16);
            var placement = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single(), orchard, orchard);
            var building = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
            building.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            station = building.GetComponent<WardenStation>();
            if (!station || station.Inventory.AmountInStock(WardenEquipment.WaterId) != 0)
                throw new InvalidDataException("Expected an empty Warden station");
            initialized = true;
            return;
        }
        if (choice == "standby")
        {
            var blueprint = templates.GetTemplate("Wildfire.FireBell.Folktails").Blueprint;
            var placement = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single(),
                new Vector3Int(34, 23, 4), new Vector3Int(32, 12, 4));
            var tower = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
            tower.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        }
        bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
        donors = entities.Entities.Select(e => e.GetComponent<FireBrigadeWorkplace>())
            .Where(d => d && d.Supported).ToArray();
        if (donors.Length == 0 || donors.Any(d => d.Volunteers)) throw new InvalidDataException("Expected protected district");
        if (choice == "volunteers")
            foreach (var donor in donors) donor.SetVolunteers(true);
        Debug.Log($"DISTRICT mode={choice} workplaces={donors.Length} opted={donors.Count(d => d.Volunteers)}");
        initialized = true;
    }

    private Placement FindSite(BlockObjectSpec spec, Vector3Int center, Vector3Int preferred)
    {
        var roads = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.GetComponent<TemplateSpec>().TemplateName == "Path")
            .Select(b => b.Coordinates)
            .Where(c => (c - center).sqrMagnitude <= 16 * 16)
            .OrderBy(c => (c - preferred).sqrMagnitude).ToArray();
        var blocks = spec.GetBlocks();
        foreach (var access in roads)
        foreach (var orientation in new[] { Orientation.Cw90, Orientation.Cw270, Orientation.Cw180, Orientation.Cw0 })
        {
            var basis = new Placement(Vector3Int.zero, orientation, default);
            var offset = PositionedEntrance.From(blocks, spec.Entrance, basis).Coordinates;
            var placement = new Placement(access - offset, orientation, default);
            if (!validator.BlocksValid(spec, placement)) continue;
            Debug.Log($"DISTRICT site={placement.Coordinates} orientation={orientation} access={access}");
            return placement;
        }
        throw new InvalidDataException($"No valid site along {roads.Length} roads");
    }

    private static PropertyInfo Receipt(string name) => typeof(BorrowedDutyExecutor).GetProperty(name,
        BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMemberException(name);

    private static readonly PropertyInfo Intake = Receipt("WaterSourceId");
    private static readonly PropertyInfo AppliedAt = Receipt("AppliedAt");
    private static readonly PropertyInfo WaterAbort = Receipt("WaterAbortReason");
    private static readonly PropertyInfo Assigned = Receipt("ReturnAssigned");
    private readonly Dictionary<Guid, string> history = new();

    private void ObserveStation(long tick)
    {
        var workers = station.Workplace.AssignedWorkers;
        var worker = workers.FirstOrDefault();
        var executor = worker?.GetComponent<WardenExecutor>();
        var equipment = worker?.GetComponent<WardenEquipment>();
        var summary = $"staff={station.Workplace.NumberOfAssignedWorkers} stock={station.Inventory.AmountInStock(WardenEquipment.WaterId)} " +
            $"fetching={station.Restocking} phase={executor?.Phase.ToString() ?? "-"} loaded={equipment?.Loaded ?? false} " +
            $"reason={executor?.ResponseReason.ToString() ?? "-"} status={station.Status}";
        if (summary == previous) return;
        previous = summary;
        Debug.Log($"WARDEN tick={tick} {summary}");
    }

    public void Observe(long tick)
    {
        if (!initialized) return;
        if (station) { ObserveStation(tick); return; }
        foreach (var entity in entities.Entities)
        {
            var worker = entity.GetComponent<BorrowedDutyExecutor>();
            if (!worker) continue;
            var escape = worker.GetComponent<WildfireCarryEmergencyExecutor>();
            var phase = escape ? escape.Phase : CarryEmergencyPhase.Inactive;
            var loaded = worker.GetComponent<WardenEquipment>().Loaded;
            if (!history.ContainsKey(worker.EntityId) && !loaded && worker.Phase == BorrowedDutyPhase.Idle &&
                phase == CarryEmergencyPhase.Inactive && WaterAbort.GetValue(worker) == null) continue;

            var location = AppliedAt.GetValue(worker) is Vector3 at
                ? $"{Mathf.FloorToInt(at.x)},{Mathf.FloorToInt(at.z)},{Mathf.FloorToInt(at.y)}" : "-";
            var state = $"phase={worker.Phase} loaded={loaded} owned={worker.NativeExecutionOwned} bound={Assigned.GetValue(worker)} " +
                $"applied={location} abort={WaterAbort.GetValue(worker) ?? "-"} escape={phase}";
            if (history.TryGetValue(worker.EntityId, out var last) && last == state) continue;
            history[worker.EntityId] = state;
            if (Intake.GetValue(worker) is Guid source)
            {
                var pos = worker.Transform.position;
                Debug.Log(FormattableString.Invariant($"INTAKE tick={tick} actor={worker.EntityId:N} phase={worker.Phase} source={source:D} at={pos.x:F2},{pos.z:F2},{pos.y:F2}"));
            }
            Debug.Log($"DUTY tick={tick} actor={worker.EntityId:N} {state}");
        }

        var summary = bell
            ? $"staff={bell.Workplace.NumberOfAssignedWorkers} keeper={bell.HasKeeper} status={response.Describe(bell, loc)}"
            : "removed";
        if (summary == previous) return;
        previous = summary;
        Debug.Log($"DISTRICT tick={tick} {summary}");
    }
}
