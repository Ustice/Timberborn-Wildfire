using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// One example from an actual rejected walk. The field may have changed
// since the last job offer, so never preserve a smoke or heat reading here.
internal readonly record struct BlockedApproach(int FireCell, WalkPoint Foot)
{
    internal RouteHazardSite? Inspect(FireSafetyField field) =>
        field.ResponseEnabled && field.TryObserve(out var current) && current.CanSuppress(FireCell)
            ? FireSafetyField.Hazards(current).Inspect(Foot)
            : null;
}

internal sealed class ApproachLocator
{
    private readonly ILoc _loc;
    private readonly FireSafetyField _field;
    private readonly Action<Vector3> _move;
    private BlockedApproach? _path;
    private RouteHazardSite? _shown;
    internal Button Button { get; }

    internal ApproachLocator(ILoc loc, FireSafetyField field, Action<Vector3> move)
    {
        _loc = loc;
        _field = field;
        _move = move;
        Button = FirePanel.ActionButton(string.Empty, Focus);
        Button.name = "WildfireBlockedApproach";
        Button.style.display = DisplayStyle.None;
    }

    internal void Show(BlockedApproach? path)
    {
        _path = path;
        var site = path?.Inspect(_field);
        if (site == _shown) return;
        _shown = site;
        Button.style.display = site.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        if (site is { } hit)
            Button.text = _loc.T("Wildfire.Route." + hit.Hazard, hit.Z);
    }

    internal void Focus()
    {
        var previous = _shown;
        Show(_path);
        if (_shown is { } hit && hit == previous)
            _move(new Vector3(hit.X + .5f, hit.Z, hit.Y + .5f));
    }
}
