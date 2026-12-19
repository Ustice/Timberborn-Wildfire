using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// Fallout is sampled on one plane per elevation. Applied doses add exact
// tile faces on top, so the organic fallout mask never clips their edges.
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

        var soil = field.WorkedSoil;
        int area = checked(field.GridWidth * field.GridHeight);
        int quads = checked(field.GridDepth + soil.Length);
        int count = checked(quads * 4);
        var result = new AshOverlayGeometry(new Vector3[count], new Color[count], new Vector2[count],
            new Vector2[count], new int[checked(quads * 6)]);
        var color = new Color(1, 1, 1, debug ? .42f : 0);
        for (int layer = 0; layer < field.GridDepth; layer++)
            Add(layer, 0, 0, layer, worked: false);
        for (int i = 0; i < soil.Length; i++)
        {
            int cell = soil[i];
            Add(field.GridDepth + i, cell % field.GridWidth, cell % area / field.GridWidth,
                cell / area, worked: true);
        }
        return result;

        void Add(int quad, int left, int bottom, int layer, bool worked)
        {
            int width = worked ? 1 : field.GridWidth;
            int height = worked ? 1 : field.GridHeight;
            int start = quad * 4;
            for (int corner = 0; corner < 4; corner++)
            {
                int index = start + corner;
                float x = left + ((corner & 1) == 0 ? 0 : width);
                float z = bottom + (corner < 2 ? 0 : height);
                result.Vertices[index] = new Vector3(x, layer + heightOffset, z);
                result.Colors[index] = color;
                result.Pattern[index] = new Vector2(x / TextureSizeInCells, z / TextureSizeInCells);
                result.Layers[index] = new Vector2(worked ? 1 : 0, layer);
            }

            int t = quad * 6;
            result.Triangles[t] = start;
            result.Triangles[t + 1] = start + 2;
            result.Triangles[t + 2] = start + 1;
            result.Triangles[t + 3] = start + 2;
            result.Triangles[t + 4] = start + 3;
            result.Triangles[t + 5] = start + 1;
        }
    }
}
