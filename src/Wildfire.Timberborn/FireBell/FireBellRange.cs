using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingRange;
using Timberborn.MapStateSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Potential geometric coverage rendered by the native range UI, independent of route safety.</summary>
public sealed class FireBellRange : BaseComponent, IAwakableComponent, IBuildingWithRange, IFinishedStateListener
{
    private readonly StackableBlockService _surfaces;
    private readonly MapSize _mapSize;
    private readonly FireResponseCoverage _coverage;
    private FireBellStation _station = null!;
    private BlockObject _blockObject = null!;
    private BuildingAccessible _buildingAccessible = null!;

    public FireBellRange(StackableBlockService surfaces, MapSize mapSize, FireResponseCoverage coverage)
    { _surfaces = surfaces; _mapSize = mapSize; _coverage = coverage; }

    // Native UI unions the coverage of buildings sharing this name.
    public string RangeName => "Wildfire.FireBell.Response";
    public void Awake()
    {
        _station = GetComponent<FireBellStation>();
        _blockObject = GetComponent<BlockObject>();
        _buildingAccessible = GetComponent<BuildingAccessible>();
    }

    public void OnEnterFinishedState() => _coverage.Bells.Add(_station);
    public void OnExitFinishedState() => _coverage.Bells.Remove(_station);

    // The native placement tool still compares the preview with other
    // posts. A selected post draws its own boundary without the union fill.
    public IEnumerable<Vector3Int> GetBlocksInRange()
    {
        if (!_blockObject.IsPreview || !_blockObject.Positioned) yield break;
        foreach (var surface in SelectedArea()) yield return surface;
        foreach (var post in _coverage.Bells)
            if (post && post.Finished)
                foreach (var surface in post.GetComponent<FireBellRange>().SelectedArea()) yield return surface;
    }

    internal IEnumerable<Vector3Int> SelectedArea() => TryGetAnchor(out var access)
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
