using UnityEngine;
using Wildfire.Core;
using Object = UnityEngine.Object;

namespace Wildfire.Timberborn.Visuals;

// The atmospheric plume is above the canopy. Trace the short path up to it
// with one shared mesh, only while sites are being lit. No simulation writes.
internal sealed class KindlingPlume : IDisposable
{
    private const int Puffs = 16, Sides = 10, MaxSites = 64;
    private readonly List<Vector3> _points = new();
    private readonly List<Color32> _colors = new();
    private readonly List<int> _faces = new();
    private readonly Mesh? _mesh;
    private readonly Material? _material;
    private Vector3 _right, _up;
    private static readonly Vector2[] Ring = Enumerable.Range(0, Sides).Select(i =>
    {
        float a = 2 * Mathf.PI * i / Sides;
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
    }).ToArray();

    internal KindlingPlume()
    {
        var shader = Shader.Find("Sprites/Default");
        if (!shader) return;
        _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        _mesh = new Mesh { name = "Wildfire kindling" };
        _mesh.MarkDynamic();
    }

    internal void Draw(KindlingPresentation cues, FireGrid grid, int maxLevel, FireSimWind wind, float scale)
    {
        var camera = Camera.main;
        if (!camera || !_mesh || !_material) return;
        _points.Clear();
        _colors.Clear();
        _faces.Clear();
        var view = camera.transform;
        _right = view.right;
        _up = view.up;
        var drift = new Vector3(wind.DirectionX, 0, wind.DirectionY) * wind.Strength;
        int visible = 0;
        void DrawSite(KindlingCue cue, float age)
        {
            var center = cue.Center(grid);
            if (center.y > maxLevel + 1) return;
            var screen = camera.WorldToViewportPoint(center);
            if (screen.z <= 0 || screen.x is < -.1f or > 1.1f || screen.y is < -.2f or > 1.2f) return;
            // Bring the curl just outside the bark, keeping intervening terrain in front.
            Plume(cue, center - view.forward * .29f, drift, scale, age);
            ++visible;
        }
        foreach (var cue in cues.Active)
        {
            if (visible == MaxSites) break;
            DrawSite(cue, 0);
        }
        for (int i = 0; i < cues.Trails.Count && visible < MaxSites; i++)
        {
            var (cue, age) = cues.Trails[i];
            DrawSite(cue, age);
        }
        if (visible == 0) return;
        _mesh!.Clear();
        _mesh.SetVertices(_points);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_faces, 0);
        Graphics.DrawMesh(_mesh, Vector3.zero, Quaternion.identity, _material!, 0, null, 0, null,
            castShadows: false, receiveShadows: false, useLightProbes: false);
    }

    private void Plume(KindlingCue cue, Vector3 root, Vector3 drift, float scale, float age)
    {
        float time = Time.time;
        float seed = (cue.Cell % 997) * .617f;
        float density = cue.Density;
        float smoke = 1 - Mathf.SmoothStep(0, 1, age / 1.5f);
        Color tint = cue.Tainted ? new(.74f, .38f, .31f) : new(.87f, .87f, .83f);
        for (int i = 0; i < Puffs; i++)
        {
            float t = Mathf.Repeat(time * .49f + i / (float)Puffs + seed % 1, 1);
            float arc = t * t;
            float angle = t * 8 + seed - time * 1.4f;
            var curl = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.04f + t * .16f);
            var rise = Vector3.up * t * (2.4f + density * 1.6f);
            var center = root + rise + curl + drift * (arc * (.4f + density * 2.5f));
            float radius = (.13f + .32f * t) * (.63f + density * .77f) * (1 + .18f * Mathf.Sin(i * 4.7f));
            float envelope = Mathf.Clamp01(t * 9) * (1 - t * t);
            Disc(center, radius, tint, scale * smoke * envelope * (.16f + density * .23f));
        }
        if (!cue.Glowing || age >= .55f) return;
        scale *= 1 - Mathf.SmoothStep(0, 1, age / .55f);
        float pulse = .9f + .1f * Mathf.Sin(time * 12 + seed);
        Disc(root, .65f * pulse, new Color(1f, .29f, .04f), scale * .39f);
        Disc(root, .26f * pulse, new Color(1f, .52f, .1f), scale * .86f);
    }

    private void Disc(Vector3 center, float radius, Color color, float alpha)
    {
        int start = _points.Count;
        _points.Add(center);
        color.a = Mathf.Clamp01(alpha);
        _colors.Add(color);
        color.a = 0;
        for (int j = 0; j < Sides; j++)
        {
            _points.Add(center + (_right * Ring[j].x + _up * Ring[j].y) * radius);
            _colors.Add(color);
            _faces.Add(start);
            _faces.Add(start + 1 + (j + 1) % Sides);
            _faces.Add(start + 1 + j);
        }
    }

    public void Dispose()
    {
        if (_mesh) Object.Destroy(_mesh);
        if (_material) Object.Destroy(_material);
    }
}
