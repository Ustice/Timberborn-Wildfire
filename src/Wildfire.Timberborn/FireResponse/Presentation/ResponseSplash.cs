using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// One mesh for the moving stream and its impact, borrowing the native water's
// shader and atlas coordinates. No persistent emitters or gameplay particles.
internal sealed class ResponseSplash : IDisposable
{
    private const int Jets = 11;
    private const int Drops = 21;
    private const int Segments = 14;
    private const int Sides = 8;
    private const int JetVertices = (Segments + 1) * Sides;
    private static readonly int DropVertices = SplashDroplet.Vertices.Length;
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
        for (int jet = 0; jet < Jets; jet++)
        {
            for (int row = 0; row < Segments; row++)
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
        for (int drop = 0; drop < Drops; drop++)
        {
            foreach (int vertex in SplashDroplet.Triangles) indices.Add(start + vertex);
            start += DropVertices;
        }
        return indices.ToArray();
    }

    private static readonly WaterPulse Pulse = WaterPulse.Bucket;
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
        return new ResponseSplash(model, source.sharedMaterial, source.gameObject.layer, uv, origin, target);
    }

    private ResponseSplash(Transform model, Material material, int layer, Vector4 uv,
        Vector3 origin, Vector3 target)
    {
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
            _root = new GameObject(Pulse.Name) { layer = layer };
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

    // The leading lip rolls out together. Smaller parcels shear off the
    // sides of the throw and follow their own arcs to the ground.
    private void Jet(int index, float elapsed)
    {
        float angle = index * 2.4f;
        bool crest = index < 3;
        float lateral = index switch { 0 => 0, 1 => -1, 2 => 1, _ => Mathf.Sin(angle) };
        float spread = Pulse.Spread * lateral * (crest ? .6f : 1.55f);
        var end = _end + _side * spread;
        var arch = Vector3.up * (Pulse.Height + (crest ? .028f * lateral : .14f * Mathf.Cos(angle)));
        float first = crest ? index * .032f : .04f + .78f * Mathf.Repeat(index * .618f, 1);
        float length = index == 0 ? 1 : crest ? .53f : .07f + .09f * Mathf.Abs(lateral);
        float radius = Pulse.Radius * (index == 0 ? 1 : crest ? .71f : .32f);

        // Sample just the airborne water. Otherwise the first frame can
        // squeeze every ring but one against the bucket.
        var (front, back) = BucketPour.Airborne(elapsed, first, length);
        int start = index * JetVertices;
        if (front == back)
        {
            Array.Fill(_vertices, front == 0 ? Vector3.zero : end, start, JetVertices);
            return;
        }
        for (int i = 0; i <= Segments; i++)
        {
            float lag = Mathf.Lerp(front, back, i / (float)Segments);
            float t = Mathf.Clamp01(Pulse.Progress(elapsed, first + length * lag, false));
            var point = end * t + arch * WaterPulse.Arc(t);
            var axis = -(end + arch * (4 - 8 * t)).normalized;
            float taper = i == 0 || i == Segments ? 0
                : Mathf.Sqrt(WaterPulse.Arc(lag)) * Mathf.Clamp01(14 * WaterPulse.Arc(t));
            float lip = crest ? (1.6f - 1.35f * lag) : 1;
            Ring(start + i * Sides, point, axis, radius * taper * lip);
        }
    }

    private void Drop(int index, float elapsed)
    {
        int start = Jets * JetVertices + index * DropVertices;
        float lag = index / (float)(Drops - 1);
        float t = Mathf.Clamp01(Pulse.Progress(elapsed, lag, true));
        var outward = new Vector3(Mathf.Cos(index * 2.4f), 0, Mathf.Sin(index * 2.4f));
        var point = _end + outward * ((.38f + .28f * lag) * t) + Vector3.up * ((.13f + .24f * Mathf.Repeat(index * .37f, 1)) * WaterPulse.Arc(t));
        float radius = .064f * (1 - t * t) * Mathf.Clamp01(12 * t);
        var shape = SplashDroplet.Vertices;
        for (int i = 0; i < shape.Length; i++)
            _vertices[start + i] = point + shape[i] * radius;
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
