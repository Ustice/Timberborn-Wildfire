using Timberborn.Navigation;
using UnityEngine;

namespace Wildfire.Research;

// The same level path for both preview and native PositionDestination.
// Reject every other kind of query so accidental shortcuts fail the bench.
internal sealed class FlatNavigation : INavigationService
{
    public bool FindPath(Vector3 start, Vector3 end, List<PathCorner> path)
    {
        if (!IsOnNavMesh(start) || !IsOnNavMesh(end)) return false;
        path.Add(new PathCorner(start, 1, 1));
        path.Add(new PathCorner(end, 1, 1));
        return true;
    }

    public bool FindPathUnlimitedRange(Vector3 start, Vector3 end, List<PathCorner> path, out float distance)
    {
        distance = Vector3.Distance(start, end);
        return FindPath(start, end, path);
    }

    public bool IsOnNavMesh(Vector3 p) => p.y == 1 && p.x >= 0 && p.x < 9 && p.z >= 0 && p.z < 9;
    public bool InStoppingProximity(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < .01f;
    public float HeuristicDistance(Vector3 a, Vector3 b) => throw new NotSupportedException();
    public bool DestinationIsReachable(Vector3 a, Vector3 b) => throw new NotSupportedException();
    public bool DestinationIsReachableUnlimitedRange(Vector3 a, Vector3 b) => throw new NotSupportedException();
    public bool FindRoadPath(Vector3 a, Vector3 b, out float d) => throw new NotSupportedException();
    public bool FindInstantRoadPath(Vector3 a, Vector3 b, out float d) => throw new NotSupportedException();
    public bool FindTerrainPath(Vector3 a, Vector3 b, out float d) => throw new NotSupportedException();
    public bool FindPathUnlimitedRange(Vector3 a, IReadOnlyList<Vector3> b, List<PathCorner> p, out float d) =>
        FindPathUnlimitedRange(a, b.Single(), p, out d);
    public bool FindRoadSpillOrTerrainPathUnlimitedRange(Vector3 a, IReadOnlyList<Vector3> b, List<PathCorner> p, out float d) =>
        throw new NotSupportedException();
    public bool FindRoadToTerrainPath(Vector3 a, Vector3 b, out Vector3 p, out float d, out float t) =>
        throw new NotSupportedException();
    public Vector3? ClosestPositionOnNavMesh(Vector3 a, float d) => throw new NotSupportedException();
}
