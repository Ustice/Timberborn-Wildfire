using Timberborn.CharacterModelSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.UILayoutSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

// A panel owns its own pins. A bell tracks its crew, a selected worker
// only their own bucket. No marker is a status or a selection target.
public sealed class BrigadeMarkers
{
    private readonly UILayout _layout;
    private readonly ILevelVisibilityService _levels;
    private readonly List<BucketPin> _pins = new(FireBellStation.BrigadeLimit);
    private readonly List<(BorrowedDutyExecutor Actor, BucketDuty Duty)> _crew = new(FireBellStation.BrigadeLimit);
    private int _attached;

    public BrigadeMarkers(UILayout layout, ILevelVisibilityService levels)
    {
        _layout = layout;
        _levels = levels;
    }

    internal bool HasVolunteer => _crew.Count != 0;

    internal BrigadeReport Track(FireBellMobilization mobilization, FireBellStation bell) =>
        mobilization.Observe(bell, _crew);

    internal void Track(BorrowedDutyExecutor actor, BucketDuty duty)
    {
        _crew.Clear();
        if (duty != BucketDuty.None) _crew.Add((actor, duty));
    }

    internal void Clear()
    {
        _crew.Clear();
        Trim(0);
    }

    private void Trim(int count)
    {
        while (_attached > count) _pins[--_attached].RemoveFromHierarchy();
    }

    private BucketPin Pin(int index)
    {
        if (index == _pins.Count) _pins.Add(new());
        var pin = _pins[index];
        if (pin.parent is null)
        {
            _layout.AddAbsoluteItem(pin);
            pin.parent?.parent?.Insert(0, pin);
        }
        _attached = Math.Max(_attached, index + 1);
        return pin;
    }

    // The panel chooses the crew. Timberborn finishes moving the visible
    // models later in the same frame, before the late singleton pass.
    internal void Project()
    {
        if (_crew.Count == 0) { Trim(0); return; }
        var camera = Camera.main;
        int count = 0;
        // Up to three active runners and one independent return per storage slot.
        Span<BucketPinLayout> positions = stackalloc BucketPinLayout[_crew.Count];
        foreach (var (actor, duty) in _crew)
        {
            if (!actor) continue;
            var model = actor.GetComponent<CharacterModel>();
            if (!model || !model.Model || !model.Model.gameObject.activeInHierarchy || !camera) continue;
            var feet = model.Position;
            if (feet.y > _levels.MaxVisibleLevel) continue;
            var point = camera.WorldToViewportPoint(feet + Vector3.up * .72f);
            if (point.z <= 0 || point.x is < 0 or > 1 || point.y is < 0 or > 1) continue;
            if (Pin(count).parent is not { } parent) break;
            var size = parent.contentRect.size;
            positions[count++] = new(point.x * size.x, (1 - point.y) * size.y, duty.Full());
        }
        Trim(count);
        Span<float> centers = stackalloc float[count];
        if (count == 0) return;
        if (!BucketPinLayout.TrySpread(positions[..count], centers, _pins[0].parent.contentRect.width))
        {
            Clear();
            return;
        }
        for (int i = 0; i < count; i++) _pins[i].Place(positions[i], centers[i]);
    }
}
