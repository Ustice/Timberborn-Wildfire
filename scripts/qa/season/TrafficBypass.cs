using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Timberborn.CharacterMovementSystem;
using Timberborn.Navigation;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Counterfactual queries only. Keep Walker, its destination and its list of corners untouched.
internal sealed class TrafficBypass(INavigationService navigation)
{
    private readonly FieldInfo nextCorner = typeof(PathFollower).GetField("_nextCornerIndex",
        BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException("Missing path progress");
    private readonly List<PathCorner> scratch = new();
    private readonly List<string> rows = new();

    public void Observe(uint tick, int actor, Walker walker, WalkHazards hazards)
    {
        var start = walker.Transform.position;
        var path = walker.PathCorners;
        int next = (int)nextCorner.GetValue(walker.PathFollower);
        if (next < 1 || next >= path.Count || hazards.Risk(Point(start)) is < 0 or >= 2) return;
        var walk = new FireWalk(hazards, Point(start), false);
        double remaining = 0;
        var prev = start;
        for (int i = next; i < path.Count; i++)
        {
            var corner = path[i].Position;
            remaining += Vector3.Distance(prev, corner);
            prev = corner;
            if (!walk.Obstruction.HasValue) walk.Advance(Point(corner));
        }
        if (walk.Obstruction is not { } hit || Point(start).DistanceTo(hit) > 3) return;
        var end = prev;
        int queries = 0;
        string result = hazards.Risk(Point(end)) is < 0 or >= 2 ? "BlockedEnd" : Probe();
        rows.Add($"{tick}\t{actor}\t{(int)hit.X},{(int)hit.Y},{(int)hit.Z}\t{result}\t{queries}");

        string Probe()
        {
            if (!navigation.IsOnNavMesh(start) || !navigation.IsOnNavMesh(end)) return "OffMesh";
            var direct = new FireWalk(hazards, Point(start), false);
            if (Follow(ref direct, start, end) && direct.CanStop && direct.Distance <= remaining + 4) return "Direct";
            var center = new Vector3((float)hit.X, (float)hit.Z, (float)hit.Y);
            foreach (var offset in Offsets)
            {
                var via = center + offset;
                if (hazards.Risk(Point(via)) is < 0 or >= 2 || !navigation.IsOnNavMesh(via)) continue;
                var alternate = new FireWalk(hazards, Point(start), false);
                if (Follow(ref alternate, start, via) && Follow(ref alternate, via, end) &&
                    alternate.CanStop && alternate.Distance <= remaining + 4) return "Bend";
            }
            return "NoBypass";
        }

        bool Follow(ref FireWalk scan, Vector3 from, Vector3 to)
        {
            queries++;
            scratch.Clear();
            if (!navigation.FindPath(from, to, scratch) || scratch.Count == 0 ||
                !navigation.InStoppingProximity(scratch[scratch.Count - 1].Position, to)) return false;
            foreach (var corner in scratch)
                if (!scan.Advance(Point(corner.Position))) return false;
            return scan.Advance(Point(to));
        }
    }

    private static readonly Vector3[] Offsets =
    {
        Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
        2 * Vector3.left, 2 * Vector3.right, 2 * Vector3.forward, 2 * Vector3.back
    };

    private static WalkPoint Point(Vector3 p) => new(p.x, p.z, p.y);
    public void Finish() => File.WriteAllLines(Path.Combine(GroveDrill.Directory, "bypass.tsv"), rows);
}
