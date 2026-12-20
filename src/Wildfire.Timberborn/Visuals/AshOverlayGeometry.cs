using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// Draw ground damage first, then loose ash, then worked soil. Keep one mesh
// and one material so scorch marks require no per-plant draw calls.
internal readonly record struct AshOverlayGeometry(
    Vector3[] Vertices, Color[] Colors, Vector2[] Pattern, Vector2[] Layers, int[] Triangles)
{
    // uv2.x values are shared with AshOverlay.shader.
    private enum Layer { Fallout = 0, Fertilizer = 1, Scorch = 2 }
    private const float TextureSizeInCells = 16f;

    internal static AshOverlayGeometry Build(TimberbornGpuFieldRendererPresentation field,
        float heightOffset, bool debug)
    {
        if (field.MaterialFieldsBuffer is null || field.TransportFieldsBuffer is null ||
            field.GridWidth <= 0 || field.GridHeight <= 0 || field.GridDepth <= 0)
            return new(Array.Empty<Vector3>(), Array.Empty<Color>(), Array.Empty<Vector2>(),
                Array.Empty<Vector2>(), Array.Empty<int>());

        var roots = field.ScorchedSoil;
        var soil = field.WorkedSoil;
        int area = checked(field.GridWidth * field.GridHeight);
        int quads = checked(roots.Length + field.GridDepth + soil.Length);
        int count = checked(quads * 4);
        var result = new AshOverlayGeometry(new Vector3[count], new Color[count], new Vector2[count],
            new Vector2[count], new int[checked(quads * 6)]);
        var color = new Color(1, 1, 1, debug ? .42f : 0);
        int next = 0;
        foreach (var mark in roots) Tile(mark.Index, Layer.Scorch, mark.Level);
        for (int layer = 0; layer < field.GridDepth; layer++)
            Add(0, 0, layer, Layer.Fallout);
        foreach (int cell in soil) Tile(cell, Layer.Fertilizer);
        return result;

        void Tile(int cell, Layer kind, int level = 0) =>
            Add(cell % field.GridWidth, cell % area / field.GridWidth, cell / area, kind, level);

        void Add(int left, int bottom, int layer, Layer kind, int level = 0)
        {
            int quad = next++;
            int width = kind == Layer.Fallout ? field.GridWidth : 1;
            int height = kind == Layer.Fallout ? field.GridHeight : 1;
            // A charred root darkens a little over two tiles across. Its local
            // coordinates travel in RG so the edge can fade across tile seams.
            float pad = kind == Layer.Scorch ? .625f : 0f;
            int start = quad * 4;
            for (int corner = 0; corner < 4; corner++)
            {
                int index = start + corner;
                float x = left + ((corner & 1) == 0 ? -pad : width + pad);
                float z = bottom + (corner < 2 ? -pad : height + pad);
                result.Vertices[index] = new Vector3(x, layer + heightOffset, z);
                result.Colors[index] = kind == Layer.Scorch
                    ? new Color(corner & 1, corner >> 1, level / 6f, 1) : color;
                result.Pattern[index] = new Vector2(x / TextureSizeInCells, z / TextureSizeInCells);
                result.Layers[index] = new Vector2((float)kind, layer);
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
