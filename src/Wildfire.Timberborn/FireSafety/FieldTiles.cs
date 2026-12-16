using UnityEngine;
using Timberborn.TerrainSystem;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// Draw over smoke and roofs without changing any game material. The UI mesh
// follows the camera even while the player has paused the simulation.
internal sealed class FieldTiles : VisualElement
{
    private readonly FieldColumns _columns = new();
    private FieldLayer _layer;
    private Matrix4x4 _projection;
    private Vector2 _drawnSize;
    private Vector2? _lastPoint;
    private FieldColumns.Reading? _lastReading;
    private readonly ITerrainService _terrain;
    private readonly Func<int, int, int, bool> _buried;
    private readonly List<Tile> _tiles = new();
    private readonly record struct Tile(FieldColumns.Reading Reading, Vector4 Center, Color32 A, Color32 B, Color32 C, Color32 D, Color32 Middle);
    private readonly List<Quad> _visible = new();
    private readonly record struct Quad(Vector2 A, Vector2 B, Vector2 C, Vector2 D, Tile Tile);

    internal FieldTiles(ITerrainService terrain)
    {
        _terrain = terrain;
        _buried = terrain.Buried;
        name = "WildfireFieldTiles";
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.top = style.left = style.right = style.bottom = 0;
        generateVisualContent += Draw;
    }

    internal static Color ColorFor(FieldLayer layer, int value)
    {
        if (layer == FieldLayer.Fire)
            return Color.Lerp(new Color32(255, 79, 38, 255), new Color32(255, 232, 91, 255), (value - 1) / 6f);
        if (layer == FieldLayer.Smoke)
            return Color.Lerp(new Color32(44, 151, 189, 255), new Color32(210, 255, 249, 255), (value - 1) / 6f);
        if (layer == FieldLayer.Contamination)
            return Color.Lerp(new Color32(147, 77, 213, 255), new Color32(255, 172, 226, 255), (value - 1) / 6f);
        Color low = new Color32(246, 186, 63, 255);
        Color hot = new Color32(232, 57, 34, 255);
        Color white = new Color32(255, 251, 210, 255);
        return value <= 9 ? Color.Lerp(low, hot, (value - 1) / 8f) : Color.Lerp(hot, white, (value - 9) / 6f);
    }

    internal int? FireAboveCutaway => _columns.FireAboveCutaway;
    internal Vector3? PeakCenter { get; private set; }

    internal int Sample(FireFieldObservation field, int top, FieldLayer layer)
    {
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        _layer = layer;
        if (layer == FieldLayer.Heat) _columns.SampleHeat(grid, field.Cells, top, _buried);
        else if (layer == FieldLayer.Fire) _columns.SampleFire(grid, field.Cells, top, _buried);
        else _columns.SampleAir(grid, field.TransportFields, top, _buried, layer);
        _visible.Clear();
        _lastPoint = null;
        PeakCenter = null;
        _tiles.Clear();
        foreach (var cell in _columns.Readings)
        {
            int x = cell.X, y = cell.Y;
            float floor = _terrain.GetTerrainHeightBelow(new Vector3Int(x, y, cell.Z));
            var center = new Vector4(x + .5f, floor + .05f, y + .5f, 1);
            // The camera should land on the painted tile. A high plume can
            // otherwise put the peak several columns from the screen center.
            if (grid.ToIndex(x, y, cell.Z) == _columns.PeakCellIndex) PeakCenter = (Vector3)center;
            _tiles.Add(new Tile(cell, center,
                Edge(x, y + 1), Edge(x + 1, y + 1), Edge(x + 1, y), Edge(x, y), Tint(cell.Value)));
        }
        MarkDirtyRepaint();
        return _columns.Peak;
    }

    // Adjacent tiles share corner shades. The center carries the exact reading.
    private Color32 Edge(int x, int y)
    {
        int sum = _columns.ValueAt(x, y) + _columns.ValueAt(x - 1, y) +
            _columns.ValueAt(x, y - 1) + _columns.ValueAt(x - 1, y - 1);
        return Tint((sum + 2) / 4);
    }

    private Color32 Tint(int value)
    {
        Color32 color = ColorFor(_layer, value);
        color.a = value == 0 ? (byte)0 : _layer == FieldLayer.Heat
            ? (byte)(60 + 8 * value) : (byte)(85 + 15 * value);
        return color;
    }

    // Hit-test the actual colored faces in reverse paint order. No picking
    // element intercepts clicks meant for buildings or the level controls.
    internal FieldColumns.Reading? Pick(Vector2 normalized)
    {
        if (style.display.value == DisplayStyle.None || normalized.x < 0 || normalized.y < 0) return null;
        if (_lastPoint == normalized) return _lastReading;
        _lastPoint = normalized;
        _lastReading = null;
        Vector2 p = new(normalized.x * _drawnSize.x, (1 - normalized.y) * _drawnSize.y);
        for (int i = _visible.Count - 1; i >= 0; i--)
        {
            var q = _visible[i];
            if (Inside(q.A, q.B) && Inside(q.B, q.C) && Inside(q.C, q.D) && Inside(q.D, q.A))
                return _lastReading = q.Tile.Reading;
        }
        return null;

        bool Inside(Vector2 a, Vector2 b) => (b.x - a.x) * (p.y - a.y) >= (b.y - a.y) * (p.x - a.x);
    }

    internal void TrackCamera()
    {
        var camera = Camera.main;
        if (!camera) return;
        var matrix = camera.projectionMatrix * camera.worldToCameraMatrix;
        if (matrix == _projection) return;
        _projection = matrix;
        _visible.Clear();
        _lastPoint = null;
        MarkDirtyRepaint();
    }

    // Keep picking and painting on exactly the same projected faces.
    internal void Project(Vector2 size)
    {
        _drawnSize = size;
        float w = size.x * .5f, h = size.y * .5f;
        _lastPoint = null;
        _visible.Clear();
        if (!(w > 0 && h > 0)) return;
        Vector4 x = _projection.GetColumn(0) * .5f, y = _projection.GetColumn(2) * .5f;
        foreach (var tile in _tiles)
        {
            var center = _projection * tile.Center;
            if (center.w <= Math.Abs(x.w) + Math.Abs(y.w) ||
                Math.Abs(center.x) > center.w * 1.4f || Math.Abs(center.y) > center.w * 1.4f) continue;
            _visible.Add(new Quad(Point(center - x + y), Point(center + x + y),
                Point(center + x - y), Point(center - x - y), tile));
        }

        Vector2 Point(Vector4 p) => new(w * (1 + p.x / p.w), h * (1 - p.y / p.w));
    }

    private void Draw(MeshGenerationContext context)
    {
        Project(contentRect.size);
        // Keep each allocation below UI Toolkit's 16-bit vertex limit.
        const int batch = 4096;
        for (int start = 0; start < _visible.Count; start += batch)
        {
            int count = Math.Min(batch, _visible.Count - start);
            var mesh = context.Allocate(5 * count, 12 * count);
            for (int i = 0; i < count; i++)
            {
                var q = _visible[start + i];
                mesh.SetNextVertex(Corner(q.A, q.Tile.A));
                mesh.SetNextVertex(Corner(q.B, q.Tile.B));
                mesh.SetNextVertex(Corner(q.C, q.Tile.C));
                mesh.SetNextVertex(Corner(q.D, q.Tile.D));
                mesh.SetNextVertex(Corner((q.A + q.C) * .5f, q.Tile.Middle));
                int j = i * 5;
                for (int side = 0; side < 4; side++)
                {
                    mesh.SetNextIndex((ushort)(j + side));
                    mesh.SetNextIndex((ushort)(j + (side + 1) % 4));
                    mesh.SetNextIndex((ushort)(j + 4));
                }
            }
        }
    }

    private static Vertex Corner(Vector2 p, Color32 color) =>
        new() { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = color };
}
