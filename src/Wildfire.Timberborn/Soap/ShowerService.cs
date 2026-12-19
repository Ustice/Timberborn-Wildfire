using Wildfire.Timberborn.Visuals;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Soap;

/// <summary>Track only occupied showers. Decide purchases on the native clock and reuse effects across visits.</summary>
public sealed class ShowerService : ITickableSingleton, ILateTickable, IUpdatableSingleton, IUnloadableSingleton
{
    private readonly List<ShowerVisit> _active = new();
    private readonly List<ShowerBubbles> _effects = new();
    private readonly SpeedManager _speed;
    private Sprite? _shell, _burst;
    private bool _visible;
    private int _seed;
    private bool _failed;

    public ShowerService(SpeedManager speed) => _speed = speed;

    internal void Track(ShowerVisit visit)
    {
        if (visit.Tracked) return;
        visit.Tracked = true;
        _active.Add(visit);
    }

    public void Tick()
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var visit = _active[i];
            if (visit && visit.Active)
            {
                visit.Check();
                continue;
            }
            if (visit) visit.Tracked = false;
            _active.RemoveAt(i);
        }
    }

    public void UpdateSingleton()
    {
        if (_failed || (_active.Count == 0 && !_visible)) return;
        try
        {
            var camera = Camera.main;
            if (!camera) return;
            foreach (var visit in _active)
                if (visit && visit.Lathering) EnsureEmitter(visit);

            _visible = false;
            var facing = camera.transform.rotation;
            foreach (var effect in _effects)
            {
                if (!effect.Visible) continue;
                effect.Draw(Time.unscaledDeltaTime, _speed.CurrentSpeed, facing,
                    _shell ??= BubbleCloud.CreateSprite(BubbleSprite.Soap), _burst ??= BubbleCloud.CreateSprite(BubbleSprite.Pop));
                _visible |= effect.Visible;
            }
        }
        catch (Exception error)
        {
            _failed = true;
            ReleaseEffects();
            Debug.LogWarning($"Wildfire disabled shower bubbles for this session. {error.Message}");
        }
    }

    private void EnsureEmitter(ShowerVisit visit)
    {
        ShowerBubbles? idle = null;
        foreach (var effect in _effects)
        {
            if (ReferenceEquals(effect.Owner, visit)) return;
            if (!effect.Visible) idle = effect;
        }
        if (idle is null) _effects.Add(idle = new ShowerBubbles());
        idle.Start(visit, ++_seed);
    }

    public void Unload()
    {
        _active.Clear();
        ReleaseEffects();
    }

    private void ReleaseEffects()
    {
        foreach (var group in _effects) group.Destroy();
        _effects.Clear();
        Release(ref _shell);
        Release(ref _burst);
        _visible = false;
    }

    private static void Release(ref Sprite? sprite)
    {
        if (!sprite) return;
        UnityEngine.Object.Destroy(sprite!.texture);
        UnityEngine.Object.Destroy(sprite);
        sprite = null;
    }
}
