using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

internal readonly record struct DeliveryDetour(Vector3 Entry, Vector3 Exit);

public sealed partial class FireSafetyField
{
    private readonly record struct Blockage(WalkPoint Center, Vector3 Direction);

    // Only an accepted delivery gets this extra search. Never run it for every
    // possible job, retreat, water source or responder target in the district.
    internal bool TryDelivery(Vector3 start, Vector3 end, out DeliveryDetour? detour)
    {
        detour = null;
        if (!TryObserve(out var field)) return false;
        var hazards = Hazards(field);
        if (Distance(hazards, start, end, false, out var blocked).HasValue) return true;
        if (blocked is not { } hit) return false;

        var direction = hit.Direction;
        if (direction.y != 0 || direction.x == 0 && direction.z == 0) return false;
        var center = new Vector3((float)hit.Center.X, (float)hit.Center.Z, (float)hit.Center.Y);
        var forward = direction.normalized;
        var lateral = Vector3.Cross(Vector3.up, forward);
        double best = double.PositiveInfinity;
        foreach (int offset in LateralOffsets)
        {
            var side = center + lateral * offset;
            var entry = CellCenter(side - forward * 2);
            var exit = CellCenter(side + forward * 2);
            if (!_navigation.IsOnNavMesh(entry) || !_navigation.IsOnNavMesh(exit)) continue;
            if (Distance(hazards, start, entry, false, out _) is not double a ||
                Distance(hazards, entry, exit, false, out _) is not double b ||
                Distance(hazards, exit, end, false, out _) is not double c || a + b + c >= best) continue;
            best = a + b + c;
            detour = new DeliveryDetour(entry, exit);
        }
        return detour.HasValue;
    }

    private static readonly int[] LateralOffsets = { 1, -1, 2, -2, 3, -3 };

    private static Vector3 CellCenter(Vector3 p) =>
        new(Mathf.Floor(p.x) + .5f, p.y, Mathf.Floor(p.z) + .5f);
}
