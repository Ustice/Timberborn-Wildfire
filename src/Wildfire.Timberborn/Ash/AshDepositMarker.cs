using Timberborn.AssetSystem;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Ash;

// Only the deposit the player asked to see gets a marker. Keep it under the
// native panels and transparent to clicks, even above a dense tree canopy.
public sealed class AshDepositMarker
{
    private readonly UILayout _layout;
    private readonly ILevelVisibilityService _levels;
    private readonly IAssetLoader _assets;
    private readonly CameraService _camera;
    private readonly VisualElement _pin;
    private readonly Image _icon;
    private readonly VisualElement _tip;
    private Vector3 _target;

    public AshDepositMarker(UILayout layout, ILevelVisibilityService levels, IAssetLoader assets, CameraService camera)
    {
        _layout = layout;
        _levels = levels;
        _assets = assets;
        _camera = camera;
        _pin = new VisualElement { name = "WildfireAshLocator", pickingMode = PickingMode.Ignore };
        var style = _pin.style;
        style.position = Position.Absolute;
        style.top = style.left = 0;
        style.width = style.height = 36;
        style.backgroundColor = (Color)new Color32(36, 42, 32, 255);
        style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = 2;
        style.borderTopLeftRadius = style.borderTopRightRadius = 18;
        style.borderBottomLeftRadius = style.borderBottomRightRadius = 18;
        _tip = new VisualElement { pickingMode = PickingMode.Ignore };
        _tip.style.position = Position.Absolute;
        _tip.style.top = 31;
        _tip.style.left = 11;
        _tip.style.width = _tip.style.height = 10;
        _tip.style.rotate = new Rotate(new Angle(45f, AngleUnit.Degree));
        _pin.Add(_tip);
        _icon = new Image { pickingMode = PickingMode.Ignore };
        _icon.style.position = Position.Absolute;
        _icon.style.top = _icon.style.bottom = _icon.style.left = _icon.style.right = 3;
        _pin.Add(_icon);
    }

    internal void Show(Vector3 target, bool tainted)
    {
        _target = target;
        _icon.sprite = _assets.Load<Sprite>(tainted ? "Sprites/Goods/ContaminatedAshIcon" : "Sprites/Goods/FertileAshIcon");
        Color trim = tainted ? new Color32(214, 162, 250, 255) : new Color32(244, 207, 125, 255);
        var style = _pin.style;
        style.borderLeftColor = style.borderRightColor = style.borderTopColor = style.borderBottomColor = trim;
        _tip.style.backgroundColor = trim;
        if (_pin.parent == null)
        {
            _layout.AddAbsoluteItem(_pin);
            // Leave the pin in the native overlay if the layout has no outer layer.
            _pin.parent?.parent?.Insert(0, _pin);
        }
        _camera.MoveTargetTo(target);
        Track();
    }

    internal void Clear() => _pin.RemoveFromHierarchy();

    internal void Track()
    {
        if (_pin.parent == null) return;
        var camera = Camera.main;
        var point = camera ? camera.WorldToViewportPoint(_target) : Vector3.zero;
        bool visible = point.z > 0 && _target.y <= _levels.MaxVisibleLevel &&
            point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1;
        var style = _pin.style;
        style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (!visible) return;
        var size = _pin.parent.contentRect.size;
        style.translate = new Translate(point.x * size.x - 18, (1 - point.y) * size.y - 45, 0);
    }
}
