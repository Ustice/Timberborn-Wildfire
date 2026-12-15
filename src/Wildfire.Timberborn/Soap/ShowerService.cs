using Wildfire.Timberborn.Visuals;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Soap;

/// <summary>Track only occupied showers. Decide purchases on the native clock and reuse effects across visits.</summary>
public sealed class ShowerService : ITickableSingleton, ILateTickable, IUpdatableSingleton, IUnloadableSingleton
{
    private readonly List<ShowerVisit> _active = new();
    private readonly List<BubbleCloud> _effects = new();
    private Sprite? _sprite;
    private int _visible;
    private bool _failed;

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
        if (_failed || (_active.Count == 0 && _visible == 0)) return;
        try
        {
            int count = 0;
            Camera? camera = null;
            foreach (var visit in _active)
            {
                if (!visit || !visit.Active || !visit.Soapy) continue;
                camera ??= Camera.main;
                if (!camera) break;
                if (_effects.Count == count)
                    _effects.Add(new BubbleCloud("Wildfire soap bubbles", _sprite ??= BubbleCloud.CreateSprite()));
                _effects[count++].Show(visit.Position, visit.Progress, camera.transform.rotation);
            }
            for (int i = count; i < _visible; i++) _effects[i].Hide();
            _visible = count;
        }
        catch (Exception error)
        {
            _failed = true;
            ReleaseEffects();
            Debug.LogWarning($"Wildfire disabled shower bubbles for this session. {error.Message}");
        }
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
        if (_sprite)
        {
            UnityEngine.Object.Destroy(_sprite!.texture);
            UnityEngine.Object.Destroy(_sprite);
            _sprite = null;
        }
        _visible = 0;
    }
}
