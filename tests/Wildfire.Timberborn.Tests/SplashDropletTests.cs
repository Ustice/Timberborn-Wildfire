using UnityEngine;
using Wildfire.Timberborn.FireResponse.Presentation;

namespace Wildfire.Timberborn.Tests;

public sealed class SplashDropletTests
{
    [Fact]
    public void ImpactIsRoundedAndClosedWithinTheOriginalMeshBudget()
    {
        var points = SplashDroplet.Vertices;
        var triangles = SplashDroplet.Triangles;
        Assert.InRange(points.Length, 1, 24);
        Assert.InRange(triangles.Length, 3, 32 * 3);
        foreach (var point in points) Assert.Equal(1f, point.magnitude, 5);

        var edges = new HashSet<(int, int)>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
            // Even the flattest face must point out and clear 80% of the radius.
            Assert.True(Vector3.Dot(normal, points[a]) > .8f);
            Assert.True(edges.Add((a, b)));
            Assert.True(edges.Add((b, c)));
            Assert.True(edges.Add((c, a)));
        }
        foreach (var (a, b) in edges) Assert.Contains((b, a), edges);
    }
}
