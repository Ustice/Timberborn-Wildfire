using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

// Only an explicit location click may change the cutaway. Never lower
// the player's limit, and leave it alone while a marker tracks its target.
public sealed class WildfireCamera
{
    private readonly CameraService _camera;
    private readonly ILevelVisibilityService _levels;

    public WildfireCamera(CameraService camera, ILevelVisibilityService levels)
    {
        _camera = camera;
        _levels = levels;
    }

    internal bool IsVisible(Vector3 target) => target.y <= _levels.MaxVisibleLevel;

    internal void Focus(Vector3 target)
    {
        // Character positions can be between levels on stairs.
        if (!IsVisible(target)) _levels.SetMaxVisibleLevel(Mathf.CeilToInt(target.y));
        _camera.MoveTargetTo(target);
    }
}
