using UnityEngine;
using Object = UnityEngine.Object;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Render the same camera before damage, after the queued update and after
// restoration. Only a visual control for the player meshes and texture pass.
internal sealed class ScorchPlate : IDisposable
{
    private const int Size = 448;
    private readonly GameObject _stage = new("Building review");
    private readonly Camera _camera;
    private readonly RenderTexture _target;
    private readonly Texture2D _pixels = new(Size, Size, TextureFormat.RGB24, false);
    private readonly string _file;

    internal ScorchPlate(GameObject model, string name)
    {
        _file = Path.Combine(Environment.GetEnvironmentVariable("NATIVE_OUTPUT"), name);
        _camera = _stage.AddComponent<Camera>();
        _target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Default, 4);
        _camera.enabled = false;
        _camera.targetTexture = _target;
        _camera.orthographic = true;
        _camera.aspect = 1;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color32(197, 217, 211, 255);
        var renderers = model.GetComponentsInChildren<MeshRenderer>();
        var bounds = renderers.First().bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        _camera.orthographicSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) * .80f;
        _camera.transform.rotation = Quaternion.Euler(28, -144, 0);
        _camera.transform.position = bounds.center - _camera.transform.forward * 15;
        LightAt(42, -177, .65f, new Color(1f, .89f, .72f));
        LightAt(28, -87, .32f, new Color(.71f, .85f, 1f));
    }

    private void LightAt(float pitch, float yaw, float intensity, Color color)
    {
        var light = new GameObject().AddComponent<Light>();
        light.transform.SetParent(_stage.transform);
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
        light.intensity = intensity;
        light.color = color;
    }

    internal Color32[] Capture(string phase)
    {
        var previous = RenderTexture.active;
        try
        {
            _camera.Render();
            RenderTexture.active = _target;
            _pixels.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            File.WriteAllBytes(_file + "-" + phase + ".png", _pixels.EncodeToPNG());
            return _pixels.GetPixels32();
        }
        finally { RenderTexture.active = previous; }
    }

    internal void Verify(Color32[] original, Color32[] damaged)
    {
        var restored = Capture("restored");
        int changed = 0, stale = 0;
        for (int i = 0; i < original.Length; i++)
        {
            if (original[i].r - damaged[i].r > 16) changed++;
            if (Math.Abs(original[i].r - restored[i].r) > 2) stale++;
        }
        Debug.Log($"BENCH scorch pixels: darkened={changed} stale={stale}");
        Require(changed > original.Length / 100 && stale == 0, "No visible damage or restoration differed");
    }

    public void Dispose()
    {
        _camera.targetTexture = null;
        RenderTexture.ReleaseTemporary(_target);
        Object.DestroyImmediate(_pixels);
        Object.DestroyImmediate(_stage);
    }
}
