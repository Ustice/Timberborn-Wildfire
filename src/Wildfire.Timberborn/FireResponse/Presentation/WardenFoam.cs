using UnityEngine;
using UnityEngine.Rendering;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal sealed class WardenFoam
{
    private readonly GameObject _root = new("Wildfire.WardenFoam") { hideFlags = HideFlags.DontSave };
    private readonly Sprite _sprite = BubbleSprites.Create(BubbleSprite.Foam);
    private readonly SpriteRenderer[] _bubbles = new SpriteRenderer[32];

    internal WardenFoam()
    {
        _root.SetActive(false);
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var bubble = new GameObject("Bubble") { hideFlags = HideFlags.DontSave };
            _bubbles[i] = bubble.AddComponent<SpriteRenderer>();
            _bubbles[i].sprite = _sprite;
            bubble.transform.SetParent(_root.transform, false);
        }
    }

    // Inflation finishes early enough to leave a visible foam blanket.
    // Fade the film in place instead of pulling it back into the nozzle.
    internal static (float Travel, float Burst, float Size, float Opacity) Sample(float elapsed, float lag)
    {
        var pulse = WaterPulse.Sprayer;
        float travel = Math.Clamp(pulse.Progress(elapsed, lag, false), 0, 1);
        float burst = Math.Clamp(pulse.Progress(elapsed, lag, true), 0, 1);
        float inflate = Smooth(burst / .42f);
        float fade = Smooth((burst - .5f) * 2);
        float size = (.25f * travel + .75f * inflate) * (1 - .16f * fade);
        return (travel, burst, size, Smooth(travel * 3) * (1 - fade));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal void Draw(WardenSpray jet, float elapsed)
    {
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
            RenderPipelineManager.beginCameraRendering += FaceCamera;
        }
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var bubble = _bubbles[i];
            var (travel, burst, size, opacity) = Sample(elapsed, i / (float)(_bubbles.Length - 1));
            bubble.enabled = opacity > 0;
            if (!bubble.enabled) continue;
            float rise = (.075f + .15f * Mathf.Repeat(i * .27f, 1)) * Mathf.Sqrt(burst);
            bubble.transform.position = jet.FoamPosition(i, travel, burst) + Vector3.up * rise;
            float diameter = .155f + .17f * Mathf.Repeat(i * .37f, 1);
            bubble.transform.localScale = Vector3.one * (diameter * size);
            bubble.color = new Color(1, 1, 1, opacity);
        }
    }

    // The camera can still turn after the worker's late update.
    private void FaceCamera(ScriptableRenderContext context, Camera camera)
    {
        if (!_root)
        {
            RenderPipelineManager.beginCameraRendering -= FaceCamera;
            return;
        }
        if (camera != Camera.main) return;
        var facing = camera.transform.rotation;
        foreach (var bubble in _bubbles) bubble.transform.rotation = facing;
    }

    internal void Hide()
    {
        if (!_root || !_root.activeSelf) return;
        RenderPipelineManager.beginCameraRendering -= FaceCamera;
        _root.SetActive(false);
    }

    internal void Destroy()
    {
        Hide();
        UnityEngine.Object.Destroy(_root);
        UnityEngine.Object.Destroy(_sprite.texture);
        UnityEngine.Object.Destroy(_sprite);
    }
}
