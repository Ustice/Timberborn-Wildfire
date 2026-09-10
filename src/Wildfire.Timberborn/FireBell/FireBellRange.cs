using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingRange;
using Timberborn.MapStateSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Potential geometric coverage rendered by the native range UI, independent of route safety.</summary>
public sealed class FireBellRange : BaseComponent, IAwakableComponent, IBuildingWithRange
{
    private readonly StackableBlockService _surfaces;
    private readonly MapSize _mapSize;
    private FireBellStation _station = null!;
    private BlockObject _blockObject = null!;
    private BuildingAccessible _buildingAccessible = null!;

    public FireBellRange(StackableBlockService surfaces, MapSize mapSize)
    { _surfaces = surfaces; _mapSize = mapSize; }

    // Native UI unions the coverage of buildings sharing this name.
    public string RangeName => "Wildfire.FireBell.Response";
    public void Awake()
    {
        _station = GetComponent<FireBellStation>();
        _blockObject = GetComponent<BlockObject>();
        _buildingAccessible = GetComponent<BuildingAccessible>();
    }

    public IEnumerable<Vector3Int> GetBlocksInRange() => TryGetAnchor(out var access)
        ? FireResponseCoverage.Surfaces(_surfaces, _mapSize.TotalSize, access, FireBellStation.ResponseRange)
        : Array.Empty<Vector3Int>();

    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();

    internal bool TryGetAnchor(out Vector3 access)
    {
        access = default;
        if (_blockObject.IsPreview)
        {
            if (!_blockObject.Positioned) return false;
            // Preview Accesses can still describe the previous placement. Native calculation
            // uses the current placement and is also what finished-state access publishes.
            access = _buildingAccessible.CalculateAccess();
            return true;
        }
        if (!_station.Finished || _station.Access.Accesses.Count == 0) return false;
        access = _station.Access.Accesses[0];
        return true;
    }
}
