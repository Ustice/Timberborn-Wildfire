using Timberborn.CharacterModelSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireBell;

// Each panel owns its own small pool. A bell tracks its crew, a selected
// worker only their own bucket. No marker is a status or a selection target.
public sealed class BrigadeMarkers
{
    private readonly UILayout _layout;
    private readonly ILevelVisibilityService _levels;

    public BrigadeMarkers(UILayout layout, ILevelVisibilityService levels)
    {
        _layout = layout;
        _levels = levels;
    }

    private readonly List<BucketPin> _pins = new(FireBellStation.BrigadeLimit);
    private readonly List<(BorrowedDutyExecutor Actor, BucketDuty Duty)> _crew = new(FireBellStation.BrigadeLimit);

    internal bool Track(FireBellMobilization mobilization, FireBellStation bell)
    {
        var best = mobilization.FindVolunteer(bell, _crew);
        int used = 0;
        foreach (var (actor, duty) in _crew)
            Place(used++, actor, duty);
        _crew.Clear();
        Clear(used);
        return best is not null;
    }

    internal void Track(BorrowedDutyExecutor actor, BucketDuty duty)
    {
        if (duty == BucketDuty.None) Clear();
        else Place(0, actor, duty);
    }

    internal void Clear(int keep = 0)
    {
        for (int i = keep; i < _pins.Count; i++)
            if (_pins[i].parent is not null) _pins[i].RemoveFromHierarchy();
    }

    private void Place(int index, BorrowedDutyExecutor actor, BucketDuty duty)
    {
        if (index == _pins.Count) _pins.Add(new());
        var pin = _pins[index];
        if (pin.parent is null)
        {
            _layout.AddAbsoluteItem(pin);
            pin.parent?.parent?.Insert(0, pin);
        }
        pin.SetWater(duty is BucketDuty.Deliver or BucketDuty.ReturnWater);
        var model = actor.GetComponent<CharacterModel>();
        var feet = model.Position;
        var camera = Camera.main;
        var point = camera ? camera.WorldToViewportPoint(feet + Vector3.up * .72f) : Vector3.zero;
        bool visible = point.z > 0 && feet.y <= _levels.MaxVisibleLevel &&
            point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1;
        pin.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (!visible || pin.parent is null) return;
        var size = pin.parent.contentRect.size;
        pin.style.translate = new Translate(point.x * size.x - 16, (1 - point.y) * size.y - 40, 0);
    }
}
