using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// One mesh for the moving stream and its impact, borrowing the native water's
// shader and atlas coordinates. No persistent emitters or gameplay particles.
internal sealed class ResponseSplash : IDisposable
{
    private const int Jets = 9;
    private const int Drops = 14;
    private const int Segments = 14;
    private const int Sides = 8;
    private const int JetVertices = (Segments + 1) * Sides;
    private const int DropVertices = 3 * Sides;
    private readonly Vector3[] _vertices = new Vector3[Jets * JetVertices + Drops * DropVertices];
    private static readonly Vector2[] Circle = Enumerable.Range(0, Sides).Select(i =>
    {
        float angle = i * (2 * Mathf.PI / Sides);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }).ToArray();
    private static readonly int[] Triangles = BuildTriangles();

    private static int[] BuildTriangles()
    {
        var indices = new List<int>();
        int start = 0;
        for (int item = 0; item < Jets + Drops; item++)
        {
            int count = item < Jets ? Segments : 2;
            for (int row = 0; row < count; row++)
            {
                for (int i = 0; i < Sides; i++)
                {
                    int a = start + i;
                    int b = start + (i + 1) % Sides;
                    indices.Add(a); indices.Add(b); indices.Add(a + Sides);
                    indices.Add(b); indices.Add(b + Sides); indices.Add(a + Sides);
                }
                start += Sides;
            }
            start += Sides;
        }
        return indices.ToArray();
    }

    private readonly WaterPulse _pulse;
    private readonly Vector3 _origin, _end, _side;
    private readonly GameObject _root;
    private readonly Mesh _mesh;

    internal static ResponseSplash Bucket(Transform model, Transform water, Vector3 origin, Vector3 target)
    {
        var source = water.GetComponentInChildren<MeshRenderer>(true);
        var coords = new List<Vector4>();
        var surface = source.GetComponent<MeshFilter>().sharedMesh;
        if (surface.isReadable) surface.GetUVs(0, coords);
        var uv = coords.Count == 0 ? Vector4.zero : coords[0];
        return new ResponseSplash(model, source.sharedMaterial, source.gameObject.layer, uv, origin, target, WaterPulse.Bucket);
    }

    internal static ResponseSplash Sprayer(Transform model, Material water, int layer, Vector3 origin, Vector3 target) =>
        new(model, water, layer, Vector4.zero, origin, target, WaterPulse.Sprayer);

    private ResponseSplash(Transform model, Material material, int layer, Vector4 uv,
        Vector3 origin, Vector3 target, WaterPulse pulse)
    {
        _pulse = pulse;
        _origin = origin;
        _end = target + Vector3.up * .08f - origin;
        _side = Vector3.Cross(Vector3.up, _end).normalized;
        if (_side == Vector3.zero) _side = model.right;
        _mesh = new Mesh { name = "Wildfire water" };
        try
        {
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.SetUVs(0, Enumerable.Repeat(uv, _vertices.Length).ToArray());
            _mesh.colors = Enumerable.Repeat(Color.white, _vertices.Length).ToArray();
            _mesh.triangles = Triangles;
            _root = new GameObject(pulse.Name) { layer = layer };
            _root.transform.SetParent(model, true);
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var sky = new MaterialPropertyBlock();
            sky.SetColor("_Color", new Color(.43f, .69f, .84f, .83f));
            sky.SetColor("_EmissionColor", new Color(.042f, .16f, .26f, 1));
            renderer.SetPropertyBlock(sky);
        }
        catch { Dispose(); throw; }
    }

    internal void Draw(float elapsed)
    {
        // World-space flight continues toward the original tree as the actor turns away.
        _root.transform.SetPositionAndRotation(_origin, Quaternion.identity);
        for (int i = 0; i < Jets; i++) Jet(i, elapsed);
        for (int i = 0; i < Drops; i++) Drop(i, elapsed);
        _mesh.vertices = _vertices;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    // Foam follows the central jet, including its small upward arc. Start
    // the splash on the near surface rather than inside a trunk.
    internal Vector3 FoamPosition(float progress)
    {
        var end = _end - Vector3.ClampMagnitude(_end, .37f);
        return _origin + end * progress + Vector3.up * (_pulse.Height * WaterPulse.Arc(progress));
    }

    private void Jet(int index, float elapsed)
    {
        float angle = index * 2.4f;
        var arch = Vector3.up * _pulse.Height;
        if (index > 0)
            arch += _side * (_pulse.Spread * Mathf.Sin(angle)) + Vector3.up * (1.4f * _pulse.Spread * Mathf.Cos(angle));
        float radius = index == 0 ? _pulse.Radius : .015f;
        int start = index * JetVertices;
        for (int i = 0; i <= Segments; i++)
        {
            float lag = i / (float)Segments;
            float launch = index switch
            {
                0 => lag,
                1 or 2 => .05f * index + lag * .58f,
                _ => .43f + .38f * Mathf.Sin(angle) + lag * .09f,
            };
            float t = Mathf.Clamp01(_pulse.Progress(elapsed, launch, false));
            var point = _end * t + arch * WaterPulse.Arc(t);
            var back = -(_end + arch * (4 - 8 * t)).normalized;
            float taper = Mathf.Sqrt(WaterPulse.Arc(lag)) * Mathf.Clamp01(20 * WaterPulse.Arc(t));
            Ring(start + i * Sides, point, back, radius * taper);
        }
    }

    private void Drop(int index, float elapsed)
    {
        int start = Jets * JetVertices + index * DropVertices;
        float lag = index / (float)(Drops - 1);
        float t = Mathf.Clamp01(_pulse.Progress(elapsed, lag, true));
        var outward = new Vector3(Mathf.Cos(index * 2.4f), 0, Mathf.Sin(index * 2.4f));
        var point = _end + outward * ((.34f + .22f * lag) * t) + Vector3.up * ((.1f + .18f * lag) * WaterPulse.Arc(t));
        float radius = .046f * (1 - t) * Mathf.Clamp01(12 * t);
        Ring(start, point - Vector3.up * radius, Vector3.up, 0);
        Ring(start + Sides, point, Vector3.up, radius);
        Ring(start + 2 * Sides, point + Vector3.up * radius, Vector3.up, 0);
    }

    private void Ring(int start, Vector3 point, Vector3 axis, float radius)
    {
        var x = (_side - axis * Vector3.Dot(_side, axis)).normalized * radius;
        var y = Vector3.Cross(axis, x);
        for (int i = 0; i < Sides; i++)
            _vertices[start + i] = point + x * Circle[i].x + y * Circle[i].y;
    }

    public void Dispose()
    {
        if (_root) { _root.SetActive(false); Object.Destroy(_root); }
        if (_mesh) Object.Destroy(_mesh);
    }
}
