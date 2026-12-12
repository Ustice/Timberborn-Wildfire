using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wildfire.Research;

internal static class WaterReview
{
    public static IEnumerable<Vector3> Surface(Transform root)
    {
        if (!root.GetComponent<MeshRenderer>().enabled) throw new InvalidDataException("Invisible splash");
        var mesh = root.GetComponent<MeshFilter>().sharedMesh;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var ab = vertices[triangles[i + 1]] - a;
            var ac = vertices[triangles[i + 2]] - a;
            // Inactive drops have collapsed faces. Their positions cannot prove impact.
            if (Vector3.Cross(ab, ac).sqrMagnitude < 1e-12f) continue;
            var point = root.TransformPoint(a);
            yield return point;
        }
    }
}
