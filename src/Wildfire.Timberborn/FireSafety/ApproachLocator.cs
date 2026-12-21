using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// One example from an actual rejected walk. The field may have changed
// since the last job offer, so never preserve a smoke or heat reading here.
// A refill has no target fire. Lingering smoke alone can stop the operator.
internal readonly record struct BlockedApproach(int? FireCell, WalkPoint Foot)
{
    internal RouteHazardSite? Inspect(FireSafetyField field) =>
        field.ResponseEnabled && field.TryObserve(out var current) &&
            (FireCell is not int fire || current.CanSuppress(fire))
            ? FireSafetyField.Hazards(current).Inspect(Foot)
            : null;
}

internal sealed class ApproachLocator
{
    private readonly ILoc _loc;
    private readonly FireSafetyField _field;
    private readonly WildfireCamera _camera;
    private readonly ApproachOutline _outline = new();
    private BlockedApproach? _path;
    private RouteHazardSite? _shown;
    internal Button Button { get; }

    internal ApproachLocator(ILoc loc, FireSafetyField field, WildfireCamera camera)
    {
        _loc = loc;
        _field = field;
        _camera = camera;
        Button = FirePanel.ActionButton(string.Empty, Focus);
        Button.name = "WildfireBlockedApproach";
        Button.RegisterCallback<DetachFromPanelEvent>(_ => _outline.RemoveFromHierarchy());
        Button.style.display = DisplayStyle.None;
    }

    internal void Show(BlockedApproach? path)
    {
        _path = path;
        var site = path?.Inspect(_field);
        if (site == _shown)
        {
            _outline.Track(_camera);
            return;
        }
        _outline.RemoveFromHierarchy();
        _shown = site;
        Button.style.display = site.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        if (site is { } hit)
            Button.text = _loc.T("Wildfire.Route." + hit.Hazard, hit.Z);
    }

    private void Focus()
    {
        var previous = _shown;
        Show(_path);
        if (_shown is { } hit && hit == previous)
            _outline.Focus(_camera, new Vector3(hit.X + .5f, hit.Z, hit.Y + .5f));
    }
}
