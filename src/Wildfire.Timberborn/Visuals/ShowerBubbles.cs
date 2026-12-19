using UnityEngine;
using Wildfire.Timberborn.Soap;

namespace Wildfire.Timberborn.Visuals;

// Keep the emitter at the last shower position when the beaver leaves.
// A different shower can start while that spray is still popping.
internal sealed class ShowerBubbles
{
    private readonly GameObject _root = new("Wildfire soap bubbles") { hideFlags = HideFlags.DontSave };
    private readonly SpriteRenderer[] _bubbles = new SpriteRenderer[SoapMotion.Count];
    private readonly SoapMotion _motion = new();
    internal ShowerVisit? Owner { get; private set; }
    internal bool Visible { get; private set; }

    internal ShowerBubbles()
    {
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var obj = new GameObject("Sud") { hideFlags = HideFlags.DontSave };
            obj.transform.SetParent(_root.transform, false);
            _bubbles[i] = obj.AddComponent<SpriteRenderer>();
        }
    }

    internal void Start(ShowerVisit visit, int seed)
    {
        Owner = visit;
        Visible = true;
        _motion.Start(seed);
        _root.SetActive(true);
    }

    internal void Draw(float seconds, float speed, Quaternion facing, Sprite shell, Sprite burst)
    {
        // Finish in place after exit, but never leave suds on a plain-water visitor.
        bool washing = Owner && Owner!.Lathering;
        if (washing) _root.transform.position = Owner!.Position;
        else if (Owner && Owner!.Active)
        {
            Stop();
            return;
        }

        _motion.Advance(washing, seconds, speed);
        bool visible = false;
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var sample = _motion.Sample(i);
            var bubble = _bubbles[i];
            bubble.enabled = sample.Size > 0;
            if (sample.Size <= 0) continue;
            visible = true;
            var transform = bubble.transform;
            transform.localPosition = new Vector3(sample.X, sample.Height, sample.Z);
            transform.rotation = facing;
            transform.localScale = Vector3.one * sample.Size;
            var sprite = sample.Burst ? burst : shell;
            if (bubble.sprite != sprite) bubble.sprite = sprite;
            bubble.color = new Color(1, 1, 1, sample.Alpha);
        }
        if (!visible && !washing) Stop();
    }

    private void Stop()
    {
        Owner = null;
        _root.SetActive(false);
        Visible = false;
    }

    internal void Destroy() => UnityEngine.Object.Destroy(_root);
}
