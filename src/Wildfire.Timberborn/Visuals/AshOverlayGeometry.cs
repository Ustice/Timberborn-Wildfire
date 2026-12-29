using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

internal readonly record struct AshOverlayLayout(
    int Width, int Height, int Depth, int[] WorkedSoil, ScorchMark[] Scorch, PathPatch[] Paths, AshLayers? FalloutLayers);

// Draw ground damage, loose ash and worked soil before native dirt paths.
// One optional submesh draws only the parts charred over existing paths.
internal readonly record struct AshOverlayGeometry(
    Vector3[] Vertices, Color[] Colors, Vector2[] Pattern, Vector2[] Layers, int[] Triangles, int PathStart = 0)
{
    // uv2.x values are shared with AshOverlay.shader.
    private enum Layer { Fallout = 0, Fertilizer = 1, Scorch = 2, Path = 3 }
    private const float TextureSizeInCells = 16f;

    internal static AshOverlayGeometry Build(TimberbornGpuFieldRendererPresentation field,
        float heightOffset, bool debug)
    {
        if (!field.HasFields)
            return new(Array.Empty<Vector3>(), Array.Empty<Color>(), Array.Empty<Vector2>(),
                Array.Empty<Vector2>(), Array.Empty<int>());

        var roots = field.ScorchedSoil;
        var soil = field.WorkedSoil;
        int area = checked(field.GridWidth * field.GridHeight);
        var fallout = !debug && field.FalloutLayers is { } observed ? observed : new AshLayers(0, field.GridDepth);
        int quads = checked(roots.Length + fallout.Count + soil.Length + field.PathPatches.Length);
        int count = checked(quads * 4);
        var result = new AshOverlayGeometry(new Vector3[count], new Color[count], new Vector2[count],
            new Vector2[count], new int[checked(quads * 6)]);
        var color = new Color(1, 1, 1, debug ? .42f : 0);
        int next = 0;
        foreach (var mark in roots) Tile(mark.Index, Layer.Scorch, mark.Level);
        foreach (var patch in field.PathPatches)
            if (!patch.AbovePath) Patch(patch);
        for (int layer = fallout.First; layer < fallout.First + fallout.Count; layer++)
            Add(0, 0, layer, Layer.Fallout);
        foreach (int cell in soil) Tile(cell, Layer.Fertilizer);
        int split = next * 6;
        foreach (var patch in field.PathPatches)
            if (patch.AbovePath) Patch(patch);
        return result with { PathStart = split };

        void Patch(PathPatch patch) =>
            Add(patch.Source.Index % field.GridWidth, patch.Source.Index % area / field.GridWidth,
                patch.Index / area, Layer.Path, patch.Source.Level, patch.Index);

        void Tile(int cell, Layer kind, int level = 0) =>
            Add(cell % field.GridWidth, cell % area / field.GridWidth, cell / area, kind, level);

        void Add(int left, int bottom, int layer, Layer kind, int level = 0, int path = 0)
        {
            int quad = next++;
            int width = kind == Layer.Fallout ? field.GridWidth : 1;
            int height = kind == Layer.Fallout ? field.GridHeight : 1;
            // A charred root darkens a little over two tiles across. Its local
            // coordinates travel in RG so the edge can fade across tile seams.
            float pad = kind is Layer.Scorch or Layer.Path ? .625f : 0f;
            int start = quad * 4;
            for (int corner = 0; corner < 4; corner++)
            {
                int index = start + corner;
                float x = left + ((corner & 1) == 0 ? -pad : width + pad);
                float z = bottom + (corner < 2 ? -pad : height + pad);
                if (kind == Layer.Path)
                {
                    int px = path % field.GridWidth, pz = path % area / field.GridWidth;
                    x = Math.Clamp(x, px, px + 1);
                    z = Math.Clamp(z, pz, pz + 1);
                }
                result.Vertices[index] = new Vector3(x, layer + heightOffset, z);
                result.Colors[index] = pad > 0
                    ? new Color((x - left + pad) / (1 + 2 * pad), (z - bottom + pad) / (1 + 2 * pad),
                        level / 6f, 1) : color;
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
