using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// A single unlit mesh. Soft overlapping discs make the body of the fog,
// with thinner, faster-looking streaks at the edge. Positions are in world
// axes so turning back to the station never swings the water around.
internal sealed class WardenSpray : IDisposable
{
    private static readonly WaterPulse Pulse = WaterPulse.Sprayer;
    private enum Layer { Mist, Streak, Splash }
    private const int Cloud = 52, Streaks = 112, Splashes = 32;
    private const int Sides = 8, Stride = Sides + 1;
    private const int Count = Cloud + Streaks + Splashes;
    private static readonly Vector2[] Circle = Enumerable.Range(0, Sides).Select(i =>
    {
        float angle = i * (Mathf.PI * 2 / Sides);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }).ToArray();
    private static readonly int[] Faces = BuildFaces();
    private readonly Vector3[] _points = new Vector3[Count * Stride];
    private readonly Color32[] _colors = new Color32[Count * Stride];
    private readonly Vector3 _origin, _end, _side, _up;
    private readonly float _width;
    private readonly GameObject _root;
    private readonly Mesh _mesh;
    private readonly Material _material;
    private readonly Color _mist, _glint;

    private static int[] BuildFaces()
    {
        var faces = new int[Count * Sides * 3];
        int at = 0;
        for (int start = 0; start < Count * Stride; start += Stride)
        for (int i = 0; i < Sides; i++)
        {
            faces[at++] = start;
            faces[at++] = start + 1 + (i + 1) % Sides;
            faces[at++] = start + 1 + i;
        }
        return faces;
    }

    internal WardenSpray(Transform model, int layer, Vector3 origin, Vector3 target, bool foam)
    {
        _origin = origin;
        _end = target + Vector3.up * .08f - origin;
        _width = Pulse.HalfWidth(_end.magnitude, 1);
        _side = Vector3.Cross(Vector3.up, _end).normalized;
        if (_side == Vector3.zero) _side = model.right;
        _up = Vector3.Cross(_end.normalized, _side);
        _mist = foam ? new Color(1, .52f, .67f) : new Color(.52f, .84f, 1);
        _glint = foam ? new Color(1, .91f, .96f) : new Color(.88f, .98f, 1);
        var shader = Shader.Find("Sprites/Default");
        if (!shader) throw new InvalidOperationException("Missing sprite shader for Warden spray");
        _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        try
        {
            _mesh = new Mesh { name = Pulse.Name };
            _mesh.MarkDynamic();
            _mesh.vertices = _points;
            _mesh.triangles = Faces;
            _root = new GameObject(Pulse.Name) { layer = layer };
            _root.transform.SetParent(model, true);
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        catch { Dispose(); throw; }
    }

    private Vector3 Center(float t) => _end * t + Vector3.up * (Pulse.Height * WaterPulse.Arc(t));

    private Vector3 Offset(int i)
    {
        float angle = 2.4f * i;
        return _side * Mathf.Sin(angle) + _up * (.68f * Mathf.Cos(angle));
    }

    // Settle on the near face of the target, clear of the trunk.
    internal Vector3 FoamPosition(int i, float travel, float burst)
    {
        float depth = .09f + .19f * Mathf.Sin(i * 1.7f);
        var near = Vector3.ClampMagnitude(_end, .32f) * (.46f + depth - .4f * burst);
        var radial = Offset(i) * (_width * (.22f + .62f * Mathf.Repeat(i * .37f, 1)));
        return _origin + Center(travel) + (radial - near) * travel;
    }

    internal void Draw(float elapsed)
    {
        _root.transform.SetPositionAndRotation(_origin, Quaternion.identity);
        var camera = Camera.main;
        if (!camera) return;
        var view = camera.transform.rotation;
        DrawLayer(Layer.Mist, 0, Cloud, elapsed, view);
        DrawLayer(Layer.Streak, Cloud, Streaks, elapsed, view);
        DrawLayer(Layer.Splash, Cloud + Streaks, Splashes, elapsed, view);
        _mesh.vertices = _points;
        _mesh.colors32 = _colors;
        _mesh.RecalculateBounds();
    }

    private void DrawLayer(Layer layer, int start, int count, float elapsed, Quaternion view)
    {
        var across = view * Vector3.right;
        var up = view * Vector3.up;
        var normal = view * Vector3.forward;
        bool impact = layer == Layer.Splash;
        for (int index = 0; index < count; index++)
        {
            int i = start + index;
            float lag = index / (float)(count - 1);
            float t = Pulse.Progress(elapsed, lag, impact);
            if (t <= 0 || t >= 1)
            {
                Array.Clear(_points, i * Stride, Stride);
                continue;
            }
            var radial = Offset(i) * _width;
            float seed = Mathf.Repeat(i * .618f, 1);
            if (layer == Layer.Mist)
            {
                var point = Center(t) + radial * ((.12f + .42f * seed) * t);
                float size = Pulse.Radius + _width * t * (.54f + .25f * seed);
                float density = Mathf.Clamp01((1 - t) * 7) * (.53f - .19f * t);
                Disc(i, point, across * size, up * size, _mist, density);
                continue;
            }
            Vector3 position, velocity;
            if (impact)
            {
                var outflow = radial * .39f + _side * (.5f * Mathf.Cos(i) * t);
                position = _end + outflow + Vector3.up * ((.1f + .23f * seed) * WaterPulse.Arc(t));
                velocity = _side * Mathf.Cos(i) + Vector3.up * (1 - 2 * t);
            }
            else
            {
                velocity = _end + radial * (.35f + .74f * seed);
                position = Center(t) + (velocity - _end) * t;
            }
            var x = Vector3.Cross(normal, velocity).normalized;
            if (x == Vector3.zero) x = across;
            var y = Vector3.Cross(x, normal);
            float width = impact ? .038f * (1 - t) : .009f + .012f * t;
            float length = impact ? width * 1.4f : (.062f + .115f * seed) * Mathf.Clamp01(t * 9);
            Disc(i, position, x * width, y * length, _glint, .93f);
        }
    }

    private void Disc(int i, Vector3 center, Vector3 x, Vector3 y, Color color, float alpha)
    {
        int start = i * Stride;
        color.a = alpha;
        _points[start] = center;
        _colors[start] = color;
        color.a = 0;
        Color32 rim = color;
        for (int j = 0; j < Sides; j++)
        {
            _points[start + 1 + j] = center + x * Circle[j].x + y * Circle[j].y;
            _colors[start + 1 + j] = rim;
        }
    }

    public void Dispose()
    {
        if (_root) { _root.SetActive(false); Object.Destroy(_root); }
        if (_mesh) Object.Destroy(_mesh);
        if (_material) Object.Destroy(_material);
    }
}
