using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

internal static class DistrictMarkers
{
    internal static void Check(long tick, EntityRegistry registry, ILoc loc)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var dangerous = typeof(OwnedStructureFireStatus).GetProperty("Dangerous", flags);
        var damaged = typeof(OwnedStructureFireStatus).GetProperty("Damaged", flags);
        var hot = new HashSet<string> { loc.T("Wildfire.Status.Hot"), loc.T("Wildfire.Status.GateHot"),
            loc.T("Wildfire.Status.PathHot") };
        var repair = new HashSet<string> { loc.T("Wildfire.Status.Damage"), loc.T("Wildfire.Status.GateDamage") };
        int heat = 0, damage = 0, paths = 0;
        var hotSpots = new List<(int X, int Y)>();
        var repairSites = new HashSet<(int X, int Y)>();
        var repairPins = new HashSet<(int X, int Y)>();
        foreach (var entity in registry.Entities)
        {
            if (entity.Deleted || !entity.Initialized || !entity.TryGetComponent<OwnedStructureFireStatus>(out var owner)) continue;
            bool danger = (bool)dangerous.GetValue(owner);
            bool closed = danger || (bool)damaged.GetValue(owner);
            int count = 0;
            foreach (var status in entity.GetComponent<StatusSubject>().ActiveStatuses)
            {
                bool isHot = hot.Contains(status.StatusDescription);
                if (!isHot && !repair.Contains(status.StatusDescription)) continue;
                if (isHot != danger || !status.IsPriorityStatus || !status.IsVisible())
                    throw new InvalidDataException("Selection lost the priority warning");
                count++;
                if (entity.GetComponent<TemplateSpec>().TemplateName == "Path")
                {
                    if (status.ShowFloatingIcon) throw new InvalidDataException("Path has a floating fire status");
                    paths++;
                    continue;
                }
                var p = entity.GetComponent<BlockObject>().Coordinates;
                if (!isHot)
                {
                    damage++;
                    repairSites.Add((p.x, p.y));
                    if (status.ShowFloatingIcon && !repairPins.Add((p.x, p.y)))
                        throw new InvalidDataException("Duplicate repair icon on stacked buildings");
                    continue;
                }
                heat++;
                if (!status.ShowFloatingIcon) continue;
                foreach (var icon in hotSpots)
                    if (Math.Abs(p.x - icon.X) < 4 && Math.Abs(p.y - icon.Y) < 4)
                        throw new InvalidDataException("Crowded heat warnings");
                hotSpots.Add((p.x, p.y));
            }
            if (count != (closed ? 1 : 0)) throw new InvalidDataException("Missing or duplicate structure status");
        }
        if ((heat > 0 && hotSpots.Count == 0) || !repairSites.SetEquals(repairPins))
            throw new InvalidDataException("No marker for active district warnings");
        UnityEngine.Debug.Log($"DISTRICT markers tick={tick} hot={heat} icons={hotSpots.Count} repair={damage} icons={repairPins.Count} paths={paths}");
    }
}
