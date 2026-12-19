using Timberborn.AssetSystem;
using Timberborn.BlockSystem;
using Timberborn.Common;
using Timberborn.Coordinates;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse;

// Farm boundaries are built from the farmer's own navigation graph. A brigade
// has several origins. Use the game's boundary tiles on our response surfaces.
public sealed class ResponseOutline : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly EntitySelectionService _selection;
    private readonly ILevelVisibilityService _levels;
    private readonly ITerrainService _terrain;
    private readonly IAssetLoader _assets;
    private readonly EventBus _events;
    private readonly Dictionary<int, Mesh> _tiles = new();
    private readonly HashSet<Vector3Int> _area = new();
    private readonly List<CombineInstance> _edges = new();
    private SelectableObject? _selected;
    private Mesh? _mesh;
    private Material? _material;
    private int _top;
    private bool _watching, _dirty;

    public ResponseOutline(EntitySelectionService selection, ILevelVisibilityService levels,
        ITerrainService terrain, IAssetLoader assets, EventBus events)
    {
        _selection = selection;
        _levels = levels;
        _terrain = terrain;
        _assets = assets;
        _events = events;
    }

    public void UpdateSingleton()
    {
        var selected = _selection.SelectedObject;
        if (!ReferenceEquals(selected, _selected))
        {
            _selected = selected;
            Watch(selected && (selected.GetComponent<FireBellRange>() || selected.GetComponent<WardenStationRange>()));
        }
        if (!_watching) return;
        if (!selected) { Watch(false); return; }
        if (_dirty || _top != _levels.MaxVisibleLevel)
        {
            _dirty = false;
            _top = _levels.MaxVisibleLevel;
            var bell = selected.GetComponent<FireBellRange>();
            Rebuild(bell ? bell.SelectedArea() : selected.GetComponent<WardenStationRange>().SelectedArea());
        }
        if (_mesh && _mesh!.vertexCount > 0)
            Graphics.DrawMesh(_mesh, Vector3.zero, Quaternion.identity, _material, Layers.UILayer, null, 0, null,
                castShadows: false, receiveShadows: false, useLightProbes: false);
    }

    private void Watch(bool active)
    {
        _dirty = true;
        if (_watching == active) return;
        _watching = active;
        if (active)
        {
            _events.Register(this);
            _terrain.TerrainHeightChanged += Changed;
        }
        else
        {
            _events.Unregister(this);
            _terrain.TerrainHeightChanged -= Changed;
        }
    }

    private void Changed(object? sender, TerrainHeightChangeEventArgs args) => _dirty = true;
    [OnEvent] public void Set(BlockObjectSetEvent _) => _dirty = true;
    [OnEvent] public void Unset(BlockObjectUnsetEvent _) => _dirty = true;
    [OnEvent] public void Finished(EnteredFinishedStateEvent _) => _dirty = true;
    [OnEvent] public void Unfinished(ExitedFinishedStateEvent _) => _dirty = true;

    private void Rebuild(IEnumerable<Vector3Int> surfaces)
    {
        _area.Clear();
        _area.UnionWith(surfaces);
        _edges.Clear();
        foreach (var cell in _area)
        {
            int mask = 0;
            foreach (var offset in Neighbors)
                mask = (mask << 1) | (_area.Contains(cell + offset) ? 0 : 1);
            if (mask == 0) continue;
            var (key, turns) = Tile(mask);
            if (!_tiles.TryGetValue(key, out var mesh))
            {
                var suffix = Convert.ToString(key, 2).PadLeft(8, '0');
                _tiles.Add(key, mesh = _assets.Load<Mesh>("Markers/TileSides/NavRangeTile" + suffix));
            }
            _edges.Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(CoordinateSystem.GridToWorldCentered(cell),
                    Quaternion.Euler(0, 90 * turns, 0), Vector3.one)
            });
        }
        _mesh?.Clear();
        if (_edges.Count == 0) return;
        _material ??= _assets.Load<Material>("Markers/TileSides/TileSide");
        _mesh ??= new Mesh { name = "Wildfire response outline", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        _mesh.CombineMeshes(_edges.ToArray());
    }

    private static readonly Vector3Int[] Neighbors =
    {
        new(0,-1,0), new(-1,-1,0), new(-1,0,0), new(-1,1,0),
        new(0,1,0), new(1,1,0), new(1,0,0), new(1,-1,0)
    };

    // Timberborn stores the smallest eight-neighbor mask of each rotation.
    internal static (int Key, int Turns) Tile(int mask)
    {
        int key = mask, turns = 0;
        for (int i = 1; i < 4; i++)
        {
            mask = ((mask << 2) | (mask >> 6)) & 255;
            if (mask < key) (key, turns) = (mask, i);
        }
        return (key, turns);
    }

    public void Unload()
    {
        Watch(false);
        if (_mesh) UnityEngine.Object.Destroy(_mesh);
    }
}
