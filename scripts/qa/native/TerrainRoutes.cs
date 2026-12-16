using Timberborn.Navigation;
using UnityEngine;

namespace Wildfire.Research;

// Supply the walkable floors, then let Timberborn build and search the
// terrain graph. These trials have no road flow fields or path transformers.
internal sealed class TerrainRoutes : INavMeshSizeProvider
{
    public Vector3Int Size { get; }

    internal TerrainRoutes(Vector3Int size) => Size = size;

    internal INavigationService Connect(IEnumerable<Vector3> floors)
    {
        var nodes = Create("NodeIdService", this);
        var groups = new NavMeshGroupService();
        var terrain = Create("InstantTerrainNavMeshGraph", nodes, groups);
        var roads = Create("InstantRoadNavMeshGraph", nodes);
        var id = (Func<Vector3, int>)Delegate.CreateDelegate(typeof(Func<Vector3, int>), nodes,
            nodes.GetType().GetMethod("WorldToId"));
        var join = (Action<int, int, int, float>)Delegate.CreateDelegate(typeof(Action<int, int, int, float>),
            terrain, terrain.GetType().GetMethod("ConnectNodes"));
        var group = groups.GetDefaultGroupId();
        var tiles = floors.ToHashSet();
        foreach (var tile in tiles)
        {
            Link(tile, tile + Vector3.right);
            Link(tile, tile + Vector3.forward);
        }

        var reachable = Create("GlobalReachabilityService", nodes, terrain);
        var mesh = Create("NavMeshService", terrain, null, nodes, null, roads, terrain, null);
        var heuristics = Create("HeuristicsCalculator", Create("DistanceCalculator", nodes), nodes);
        var heap = Create("BinaryHeapFactory", nodes);
        var distance = new NavigationDistance();
        var district = Create("InstantDistrictMap", roads, terrain, Create("DistrictRoadFlowFieldGenerator", heap),
            Create("RoadSpillFlowFieldGenerator", nodes), distance, Create("InstantDistrictObstacleService", nodes));
        var flow = Create("FlowFieldPathFinder", nodes, Create("FlowFieldPathBuilder", terrain, nodes),
            Create("FlowFieldPathTransformer", (object)Array.Empty<IPathTransformer>()));
        var paths = Create("PathfindingService", Create("TerrainFlowFieldCache"), Create("RoadFlowFieldCache"),
            Create("TerrainAStarPathfinder", heuristics, heap), Create("TerrainFlowFieldGenerator", heap, groups),
            Create("RoadFlowFieldGenerator", heap), Create("RoadAStarPathfinder", heuristics, heap),
            nodes, terrain, roads, roads, district, district, flow);
        return (INavigationService)Create("NavigationService", paths, null, mesh, reachable, distance, groups);

        void Link(Vector3 a, Vector3 b)
        {
            if (tiles.Contains(b)) join(id(a), id(b), group, 1);
        }
    }

    private static object Create(string name, params object[] arguments)
    {
        var type = typeof(INavigationService).Assembly.GetType("Timberborn.Navigation." + name, true);
        var instance = Activator.CreateInstance(type, arguments);
        type.GetMethod("Load", Type.EmptyTypes)?.Invoke(instance, null);
        return instance;
    }
}
