using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// Draw over smoke and roofs without changing any game material. The UI mesh
// follows the camera even while the player has paused the simulation.
internal sealed class HeatTiles : VisualElement
{
    private readonly HeatColumns _columns = new();
    private Matrix4x4 _projection;
    private readonly List<Quad> _visible = new();
    private readonly record struct Quad(Vector2 A, Vector2 B, Vector2 C, Vector2 D, Color32 Tint);

    internal HeatTiles()
    {
        name = "WildfireHeatTiles";
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.top = style.left = style.right = style.bottom = 0;
        generateVisualContent += Draw;
    }

    internal static Color ColorFor(int heat)
    {
        Color low = new Color32(246, 186, 63, 255);
        Color hot = new Color32(232, 57, 34, 255);
        Color white = new Color32(255, 251, 210, 255);
        return heat <= 9 ? Color.Lerp(low, hot, (heat - 1) / 8f) : Color.Lerp(hot, white, (heat - 9) / 6f);
    }

    internal int Sample(FireFieldObservation field, int top)
    {
        _columns.Sample(new FireGrid(field.Width, field.Height, field.Depth), field.Cells, top);
        MarkDirtyRepaint();
        return _columns.Peak;
    }

    internal void TrackCamera()
    {
        var camera = Camera.main;
        if (!camera) return;
        var matrix = camera.projectionMatrix * camera.worldToCameraMatrix;
        if (matrix == _projection) return;
        _projection = matrix;
        MarkDirtyRepaint();
    }

    private void Draw(MeshGenerationContext context)
    {
        float w = contentRect.width * .5f, h = contentRect.height * .5f;
        if (!(w > 0 && h > 0)) return;
        _visible.Clear();
        for (int i = 0; i < _columns.Readings.Count; i++)
        {
            var cell = _columns.Readings[i];
            var center = _projection * new Vector4(cell.X + .5f, cell.Z + .35f, cell.Y + .5f, 1);
            if (center.w <= 0 || Math.Abs(center.x) > center.w * 1.4f || Math.Abs(center.y) > center.w * 1.4f) continue;
            float r = .35f + .008f * cell.Heat;
            Vector4 x = _projection.GetColumn(0) * r, y = _projection.GetColumn(2) * r;
            if (center.w <= Math.Abs(x.w) + Math.Abs(y.w)) continue;
            Color32 tint = ColorFor(cell.Heat);
            tint.a = (byte)(115 + cell.Heat * 8);
            _visible.Add(new Quad(Point(center - x + y), Point(center + x + y),
                Point(center + x - y), Point(center - x - y), tint));
        }

        // Keep each allocation below UI Toolkit's 16-bit vertex limit.
        const int batch = 8192;
        for (int start = 0; start < _visible.Count; start += batch)
        {
            int count = Math.Min(batch, _visible.Count - start);
            var mesh = context.Allocate(4 * count, 6 * count);
            for (int i = 0; i < count; i++)
            {
                var tile = _visible[start + i];
                mesh.SetNextVertex(Corner(tile.A, tile.Tint));
                mesh.SetNextVertex(Corner(tile.B, tile.Tint));
                mesh.SetNextVertex(Corner(tile.C, tile.Tint));
                mesh.SetNextVertex(Corner(tile.D, tile.Tint));
                int j = i * 4;
                mesh.SetNextIndex((ushort)j);
                mesh.SetNextIndex((ushort)(j + 1));
                mesh.SetNextIndex((ushort)(j + 2));
                mesh.SetNextIndex((ushort)(j + 2));
                mesh.SetNextIndex((ushort)(j + 3));
                mesh.SetNextIndex((ushort)j);
            }
        }

        Vector2 Point(Vector4 p) => new(w * (1 + p.x / p.w), h * (1 - p.y / p.w));
    }

    private static Vertex Corner(Vector2 p, Color32 color) =>
        new() { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = color };
}
