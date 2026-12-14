using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// One top-facing quad per elevation. The shader selects the visible cells from
// the atmospheric buffer. Keep mesh construction independent of the Unity scene.
internal readonly record struct AshOverlayGeometry(
    Vector3[] Vertices, Color[] Colors, Vector2[] Pattern, Vector2[] Layers, int[] Triangles)
{
    private const float TextureSizeInCells = 16f;

    internal static AshOverlayGeometry Build(TimberbornGpuFieldRendererPresentation field,
        float heightOffset, bool debug)
    {
        if (field.MaterialFieldsBuffer is null || field.TransportFieldsBuffer is null ||
            field.GridWidth <= 0 || field.GridHeight <= 0 || field.GridDepth <= 0)
            return new(Array.Empty<Vector3>(), Array.Empty<Color>(), Array.Empty<Vector2>(),
                Array.Empty<Vector2>(), Array.Empty<int>());

        int count = checked(field.GridDepth * 4);
        var result = new AshOverlayGeometry(new Vector3[count], new Color[count], new Vector2[count],
            new Vector2[count], new int[checked(field.GridDepth * 6)]);
        var color = new Color(1, 1, 1, debug ? .42f : 0);
        for (int layer = 0; layer < field.GridDepth; layer++)
        {
            int start = layer * 4;
            for (int corner = 0; corner < 4; corner++)
            {
                int index = start + corner;
                float x = (corner & 1) == 0 ? 0 : field.GridWidth;
                float z = corner < 2 ? 0 : field.GridHeight;
                result.Vertices[index] = new Vector3(x, layer + heightOffset, z);
                result.Colors[index] = color;
                result.Pattern[index] = new Vector2(x / TextureSizeInCells, z / TextureSizeInCells);
                result.Layers[index] = new Vector2(0, layer);
            }

            int t = layer * 6;
            result.Triangles[t] = start;
            result.Triangles[t + 1] = start + 2;
            result.Triangles[t + 2] = start + 1;
            result.Triangles[t + 3] = start + 2;
            result.Triangles[t + 4] = start + 3;
            result.Triangles[t + 5] = start + 1;
        }
        return result;
    }
}
