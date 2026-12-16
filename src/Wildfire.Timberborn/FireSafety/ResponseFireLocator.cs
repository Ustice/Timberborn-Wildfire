using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireSafety;

// Count burning map tiles, not canopy layers. The nearest flame is only a
// camera destination. It says nothing about the safety of a particular walk.
internal readonly record struct ResponseFires(int Tiles, Vector3 Nearest);

internal sealed class ResponseFireLocator
{
    private readonly ILoc _loc;
    private readonly WardenTargetSelector _targets;
    private readonly Func<Vector3?> _entrance;
    private readonly int _range;
    private readonly Action<Vector3> _move;
    private ResponseFires _shown;
    internal Button Button { get; }

    internal ResponseFireLocator(ILoc loc, WardenTargetSelector targets, Func<Vector3?> entrance,
        int range, Action<Vector3> move)
    {
        _loc = loc;
        _targets = targets;
        _entrance = entrance;
        _range = range;
        _move = move;
        Button = FirePanel.ActionButton(string.Empty, Focus);
        Button.name = "WildfireShowFire";
        Button.style.display = DisplayStyle.None;
    }

    internal ResponseFires Refresh()
    {
        var fires = _entrance() is { } center ? _targets.Survey(center, _range) : default;
        if (fires.Tiles != _shown.Tiles)
        {
            Button.style.display = fires.Tiles > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (fires.Tiles > 0)
                Button.text = fires.Tiles == 1 ? _loc.T("Wildfire.ShowFire.One") : _loc.T("Wildfire.ShowFire.Many", fires.Tiles);
        }
        return _shown = fires;
    }

    private void Focus()
    {
        if (Refresh() is { Tiles: > 0 } fires) _move(fires.Nearest);
    }
}
