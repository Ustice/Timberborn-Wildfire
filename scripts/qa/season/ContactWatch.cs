using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Beavers;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Beavers;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Disposable factory only. Substitute the sampled coordinates of two adults
// during three steps. Neither actor moves. The fire and both needs stay native.
internal sealed class ContactWatch(ITimberbornBeaverPositionProvider original, TimberbornFireRuntime runtime,
    string dry, string wet) : ITimberbornBeaverPositionProvider
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Read<T>(object owner, string field) =>
        (T)owner.GetType().GetField(field, Private).GetValue(owner);

    public static void Install(TimberbornFireRuntime runtime, string file)
    {
        if (File.ReadAllText(file) == "start")
        {
            var residents = Read<EntityRegistry>(runtime, "_entityRegistry").Entities
                .Where(e => e.TryGetComponent(out Beaver _) && e.TryGetComponent(out Worker _) &&
                    e.GetComponent<Character>().Alive)
                .Select(e => (e.EntityId, Needs: e.GetComponent<NeedManager>()))
                .Where(r => r.Needs.HasNeed("Injury") && r.Needs.HasNeed("WetFur") &&
                    r.Needs.GetNeedPoints("Injury") == 0 && !r.Needs.AnyNeedIsInCriticalState())
                .OrderBy(r => r.EntityId).ToArray();
            var a = residents.First(r => r.Needs.GetNeedPoints("WetFur") == 0);
            var b = residents.First(r => r.Needs.GetNeedPoints("WetFur") > .6f && r.Needs.GetNeedWellbeing("WetFur") > 0);
            File.WriteAllLines(file, new[] { a.EntityId.ToString(), b.EntityId.ToString() });
        }
        string[] pair = File.ReadAllLines(file);
        if (pair.Length != 2 || Guid.Parse(pair[0]) == Guid.Parse(pair[1]))
            throw new InvalidDataException("Expected two distinct residents");
        // Keep the archived contact trial usable with packages through .231.
        var exposure = typeof(TimberbornFireRuntime).GetField("_residents", Private)?.GetValue(runtime);
        var telemetry = exposure is null
            ? Read<TimberbornBeaverFieldExposureTelemetry>(runtime, "_beaverFieldExposureTelemetry")
            : Read<TimberbornBeaverFieldExposureTelemetry>(exposure, "_telemetry");
        var provider = telemetry.GetType().GetField("_positionProvider", Private);
        provider.SetValue(telemetry, new ContactWatch((ITimberbornBeaverPositionProvider)provider.GetValue(telemetry),
            runtime, pair[0], pair[1]));
    }

    public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid)
    {
        var snapshot = original.GetPositions(grid);
        var tick = Read<TimberbornFireSystem>(runtime, "_fireSystem").LastTick;
        if (tick is not (3 or 4 or 5)) return snapshot;
        var cells = Read<ITimberbornCellFieldReader>(runtime, "_observedCellsReader").ReadFireCells();
        int hit = Enumerable.Range(0, cells.Count).First(i => cells[i] >> 13 > 0 && (cells[i] & 15) > 0);
        var (x, y, z) = grid.FromIndex(hit);
        var positions = snapshot.Beavers.ToArray();
        foreach (var id in new[] { dry, wet })
        {
            int slot = Array.FindIndex(positions, p => p.BeaverId == id);
            if (slot < 0) throw new InvalidDataException("Expected the original pair");
            positions[slot] = new(id, x, y, z, x + .5f, z, y + .5f);
        }
        Debug.Log($"CONTACT tick={tick} cell={hit} packed={cells[hit]}");
        return TimberbornBeaverPositionSnapshot.Available(positions);
    }
}
