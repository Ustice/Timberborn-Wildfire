using UnityEngine;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// Subdivide an octahedron once. Sharing the edges gives a rounded impact
// drop with 18 vertices and the same 32 triangles as two capped cones.
internal static class SplashDroplet
{
    private static readonly Vector3[] Points;
    private static readonly int[] Faces;

    internal static ReadOnlySpan<Vector3> Vertices => Points;
    internal static ReadOnlySpan<int> Triangles => Faces;

    static SplashDroplet()
    {
        var points = new List<Vector3>();
        var faces = new List<int>();
        Vector3[] equator = { Vector3.right, Vector3.back, Vector3.left, Vector3.forward };
        for (int i = 0; i < equator.Length; i++)
        {
            var a = equator[i];
            var b = equator[(i + 1) % equator.Length];
            Subdivide(a, b, Vector3.up);
            Subdivide(b, a, Vector3.down);
        }
        Points = points.ToArray();
        Faces = faces.ToArray();

        void Subdivide(Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = (a + b).normalized;
            var bc = (b + c).normalized;
            var ca = (c + a).normalized;
            Triangle(a, ab, ca);
            Triangle(b, bc, ab);
            Triangle(c, ca, bc);
            Triangle(ab, bc, ca);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            faces.Add(Index(a));
            faces.Add(Index(b));
            faces.Add(Index(c));
        }

        int Index(Vector3 point)
        {
            int index = points.IndexOf(point);
            if (index >= 0) return index;
            points.Add(point);
            return points.Count - 1;
        }
    }
}
