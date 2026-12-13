using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Wildfire.Timberborn.Beavers.Emergency;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// A prepared district pays for a keeper through the ordinary job scheduler.
// No worker picks, forced actions, source edits, water grants or fire commands.
public sealed class DistrictWatch(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, EntityRegistry entities, FireBellMobilization response, ILoc loc)
{
    private FireBellStation bell;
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

    public void Prepare(string choice)
    {
        if (choice == "standby")
        {
            var blueprint = templates.GetTemplate("Wildfire.FireBell.Folktails").Blueprint;
            var placement = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single());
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

    private Placement FindSite(BlockObjectSpec spec)
    {
        var roads = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.GetComponent<TemplateSpec>().TemplateName == "Path")
            .Select(b => b.Coordinates)
            .Where(c => (c - new Vector3Int(34, 23, 4)).sqrMagnitude <= 16 * 16)
            .OrderBy(c => (c - new Vector3Int(32, 12, 4)).sqrMagnitude).ToArray();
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

    private static readonly PropertyInfo AppliedAt = Receipt("AppliedAt");
    private static readonly PropertyInfo WaterAbort = Receipt("WaterAbortReason");
    private static readonly PropertyInfo Assigned = Receipt("ReturnAssigned");
    private readonly Dictionary<Guid, string> history = new();

    public void Observe(long tick)
    {
        if (!initialized) return;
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
