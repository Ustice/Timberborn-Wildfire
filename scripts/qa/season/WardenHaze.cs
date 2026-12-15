using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.CharacterNavigation;
using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Only the private safety observation changes. Keep the native walk, water,
// simulated fire, saved world and resident health readings untouched.
internal sealed class WardenHaze(ITimberbornTransportFieldReader reader, FireSafetyField field,
    long start, int cell) : ITimberbornTransportFieldReader
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Install(TimberbornFireRuntime runtime, FireSafetyField field, WardenExecutor worker)
    {
        var member = typeof(TimberbornFireRuntime).GetField("_observedTransportReader", Private);
        if (member?.GetValue(runtime) is not ITimberbornTransportFieldReader reader)
            throw new InvalidDataException("Missing transport reader");
        var target = (WardenTarget)typeof(WardenExecutor).GetField("_target", Private).GetValue(worker);
        var navigation = (INavigationService)typeof(FireSafetyField).GetField("_navigation", Private).GetValue(field);
        var from = worker.GetComponent<Navigator>().CurrentAccessOrPosition();
        var path = new List<PathCorner>();
        if (!field.SafeRoute(from, target.Approach) || !navigation.FindPath(from, target.Approach, path))
            throw new InvalidDataException("Expected a clear direct route at pickup");
        // Cover a tile near the middle of this actual native walk, away from either endpoint.
        var middle = (target.Approach + from) / 2;
        var hit = from;
        var previous = from;
        foreach (var corner in path)
        {
            var delta = corner.Position - previous;
            var sample = previous + Vector3.Project(middle - previous, delta);
            if (Vector3.Dot(sample - previous, delta) < 0) sample = previous;
            if (Vector3.Dot(sample - corner.Position, delta) > 0) sample = corner.Position;
            if ((sample - middle).sqrMagnitude < (hit - middle).sqrMagnitude) hit = sample;
            previous = corner.Position;
        }
        int x = Mathf.FloorToInt(hit.x), y = Mathf.FloorToInt(hit.z), z = Mathf.FloorToInt(hit.y);
        if (z != 16 || (from - hit).magnitude < 2 || (target.Approach - hit).magnitude < 2)
            throw new InvalidDataException("Unexpected route to the grove");
        int cell = x + 128*y + 128*128*(z + 1);
        member.SetValue(runtime, new WardenHaze(reader, field, field.Revision, cell));
        Debug.Log($"WARDEN_HAZE revision={field.Revision} cell={cell} target={target.CellIndex} from={from} to={target.Approach}");
    }

    public IReadOnlyList<uint> ReadTransportFields()
    {
        var air = reader.ReadTransportFields();
        if (field.Revision <= start || field.Revision > start + 8) return air;
        if (air.Count != 128*128*33) throw new InvalidDataException("Unexpected grid");
        var copy = air.ToArray();
        copy[cell] |= 3u << 3;
        return copy;
    }
}
