using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// An isolated field over the real farm. Only ask the game for paths. Never
// publish a hazard, change a worker's destination or write a path into Walker.
internal sealed class SmokeRoute(INavigationService navigation)
{
    private readonly FireGrid grid = new(128, 128, 33);
    private readonly Vector3 source = new(59.5f, 16, 66.5f);
    private readonly Vector3 target = new(67.5f, 16, 52.5f);

    public void Run()
    {
        var direct = Leg(source, target) ?? throw new InvalidDataException("No path to crop");
        var gas = new uint[grid.CellCount];
        var field = new WalkHazards(grid, new ushort[grid.CellCount], gas);
        double? Distance(List<PathCorner> path)
        {
            var walk = new FireWalk(field, Point(source), false);
            foreach (var corner in path)
                if (!walk.Advance(Point(corner.Position))) return null;
            return walk.Advance(Point(target)) && walk.CanStop ? walk.Distance : null;
        }

        double original = Distance(direct) ?? throw new InvalidDataException("Invalid direct route");
        var middle = Along(direct, original / 2);
        int tile = grid.ToIndex((int)middle.x, (int)middle.z, (int)middle.y + 1);
        gas[tile] = new WildfireTransportFieldState(0, 2, 0, 0, 0, false).Pack();
        if (Distance(direct) != original) throw new InvalidDataException("Light smoke rejected");
        gas[tile] = new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack();
        if (Distance(direct).HasValue) throw new InvalidDataException("Toxic haze accepted");
        gas[tile] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        if (Distance(direct).HasValue) throw new InvalidDataException("Dense smoke accepted");

        Write("direct", direct);
        Debug.Log($"SMOKE_PROBE center={middle} tile={tile}");
        var forward = (Along(direct, original/2 + 1) - Along(direct, original/2 - 1)).normalized;
        var lateral = Vector3.Cross(Vector3.up, forward).normalized;
        int probes = 0;
        List<PathCorner> best = null;
        double shortest = double.PositiveInfinity;
        foreach (int offset in new[] { 1, -1, 2, -2, 3, -3 })
        {
            var aim = middle + lateral * offset;
            Vector3 Via(float steps)
            {
                var p = aim + forward * steps;
                return new Vector3(Mathf.Floor(p.x) + .5f, source.y, Mathf.Floor(p.z) + .5f);
            }
            var entry = Via(-2);
            var exit = Via(2);
            Debug.Log($"SMOKE_PROBE offset={offset} entry={entry} exit={exit}");
            if (!navigation.IsOnNavMesh(entry) || !navigation.IsOnNavMesh(exit)) continue;
            probes++;
            var path = Leg(source, entry);
            if (path == null || Leg(path[path.Count-1].Position, exit) is not { } bypass) continue;
            path.AddRange(bypass);
            if (Leg(path[path.Count-1].Position, target) is not { } finish) continue;
            path.AddRange(finish);
            Write("candidate"+offset, path);
            // Check the entire walk in order. Never renew the escape budget at the join.
            if (Distance(path) is not double length || length >= shortest) continue;
            best = path;
            shortest = length;
        }
        if (best == null) throw new InvalidDataException("No detour in probe budget");
        // Move the same plume to a remote, unused tile, then reconsider the original walk.
        gas[0] = gas[tile];
        gas[tile] = 0;
        if (Distance(direct) != original) throw new InvalidDataException("Route remained blocked");
        Debug.Log(FormattableString.Invariant($"SMOKE_ROUTE tile={tile} probes={probes} direct={original:R} detour={shortest:R}"));
        Write("detour", best);
    }

    private List<PathCorner> Leg(Vector3 start, Vector3 end)
    {
        var path = new List<PathCorner>();
        if (!navigation.FindPath(start, end, path) || path.Count == 0 ||
            !navigation.InStoppingProximity(path[path.Count-1].Position, end)) return null;
        return path;
    }

    private Vector3 Along(List<PathCorner> path, double remaining)
    {
        var from = source;
        foreach (var corner in path)
        {
            float length = Vector3.Distance(from, corner.Position);
            if (remaining <= length && length > 0) return Vector3.Lerp(from, corner.Position, (float)(remaining / length));
            remaining -= length;
            from = corner.Position;
        }
        throw new InvalidDataException("No midpoint");
    }

    private static WalkPoint Point(Vector3 v) => new(v.x, v.z, v.y);

    private void Write(string name, IEnumerable<PathCorner> path)
    {
        var points = path.Select(p => p.Position).Prepend(source).Append(target);
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, name + ".csv"),
            points.Select(p => FormattableString.Invariant($"{p.x:R},{p.z:R},{p.y:R}")));
    }
}
