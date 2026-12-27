using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Coordinates;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Fan;

// The native range fill can end at a path even when the air keeps moving
// over a canal. Mark the actual outlet using Timberborn's valve arrow.
public sealed class FanOutletMarker : BaseComponent, IAwakableComponent, IUpdatableComponent,
    ISelectionListener, IPreviewSelectionListener, IPostPlacementChangeListener
{
    private readonly MarkerDrawerFactory _markers;
    private readonly ILevelVisibilityService _levels;
    private BlockObject _block = null!;
    private FanRange _range = null!;
    private MeshDrawer? _arrow;
    private Matrix4x4 _pose;
    private float _refreshAt;
    public Vector3Int? Outlet { get; private set; }

    public FanOutletMarker(MarkerDrawerFactory markers, ILevelVisibilityService levels)
    {
        _markers = markers;
        _levels = levels;
    }

    public void Awake()
    {
        _block = GetComponent<BlockObject>();
        _range = GetComponent<FanRange>();
        DisableComponent();
    }

    public void OnPreviewSelect() => OnSelect();
    public void OnPreviewUnselect() => OnUnselect();
    public void OnPostPlacementChanged() => _refreshAt = 0;

    public void OnSelect()
    {
        _refreshAt = 0;
        EnableComponent();
    }

    public void OnUnselect()
    {
        DisableComponent();
        Outlet = null;
        _range.ShowObstruction(false);
    }

    public void Update()
    {
        // Rotation and movement take effect immediately. Water can also
        // shorten a stationary fan's reach while the player is watching.
        if (Time.unscaledTime >= _refreshAt)
        {
            _refreshAt = Time.unscaledTime + .25f;
            var line = _range.CurrentLine();
            Outlet = line.Outlet;
            if (!_block.IsPreview) _range.UpdateSelection(_block.IsFinished && !Outlet.HasValue);
            if (Outlet is { } p)
            {
                var center = CoordinateSystem.GridToWorld(new Vector3(p.x + .5f, p.y + .5f, p.z + .05f));
                var rotation = Quaternion.AngleAxis(90f + _block.Orientation.ToAngle(), Vector3.up);
                if (line.Direction.z != 0)
                {
                    center.y += .45f;
                    rotation *= Quaternion.AngleAxis(-90f, Vector3.forward);
                }
                _pose = Matrix4x4.TRS(center, rotation, Vector3.one);
            }
        }
        if (Outlet is not { } cell || cell.z - 1 > _levels.MaxVisibleLevel) return;
        _arrow ??= _markers.CreateArrowMarkerDrawer();
        _arrow.Draw(_pose);
    }
}
