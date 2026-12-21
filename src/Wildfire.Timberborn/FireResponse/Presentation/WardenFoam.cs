using UnityEngine;
using UnityEngine.Rendering;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal sealed class WardenFoam
{
    private readonly GameObject _root = new("Wildfire.WardenFoam") { hideFlags = HideFlags.DontSave };
    private readonly Sprite _sprite = BubbleSprites.Create(BubbleSprite.Foam);
    private readonly Transform[] _bubbles = new Transform[21];

    internal WardenFoam()
    {
        _root.SetActive(false);
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var bubble = new GameObject("Bubble") { hideFlags = HideFlags.DontSave };
            bubble.AddComponent<SpriteRenderer>().sprite = _sprite;
            bubble.transform.SetParent(_root.transform, false);
            _bubbles[i] = bubble.transform;
        }
    }

    // One set of bubbles travels down the jet, fans out at the surface
    // and pops. The last one ends with the last water droplet.
    internal static (float Travel, float Burst, float Size) Sample(float elapsed, float lag)
    {
        var pulse = WaterPulse.Sprayer;
        float travel = Math.Clamp(pulse.Progress(elapsed, lag, false), 0, 1);
        float burst = Math.Clamp(pulse.Progress(elapsed, lag, true), 0, 1);
        float envelope = Math.Clamp(Math.Min(travel, 1 - burst) * 6, 0, 1);
        return (travel, burst, envelope * (.52f + .48f * MathF.Sqrt(burst)));
    }

    internal void Draw(ResponseSplash jet, float elapsed)
    {
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
            RenderPipelineManager.beginCameraRendering += FaceCamera;
        }
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var bubble = _bubbles[i];
            var (travel, burst, size) = Sample(elapsed, i / (float)(_bubbles.Length - 1));
            if (size <= 0)
            {
                bubble.localScale = Vector3.zero;
                continue;
            }
            float angle = i * 2.4f;
            float radius = .038f * travel + (.07f + .39f * Mathf.Repeat(i * .61f, 1)) * Mathf.Sqrt(burst);
            float rise = .22f + .47f * Mathf.Repeat(i * .27f, 1);
            var offset = new Vector3(Mathf.Sin(angle) * radius, rise * burst, Mathf.Cos(angle) * radius);
            bubble.position = jet.FoamPosition(travel) + offset;
            float diameter = .16f + .18f * Mathf.Repeat(i * .37f, 1);
            bubble.localScale = Vector3.one * (diameter * size);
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
        foreach (var bubble in _bubbles) bubble.rotation = facing;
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
