using UnityEngine;
using Timberborn.TerrainSystem;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

internal enum FieldMap { Heat, Air, Risk }

internal readonly record struct FieldPoint(FieldColumns.Reading? Background, FieldColumns.Reading? Marker);
internal readonly record struct FieldPeaks(int Background, int Marker, int? HiddenFire)
{
    internal bool Any => Background > 0 || Marker > 0;
}

// Draw over smoke and roofs without changing any game material. The UI mesh
// follows the camera even while the player has paused the simulation.
internal sealed class FieldTiles : VisualElement
{
    private readonly FieldColumns _columns = new();
    private readonly FieldColumns _markers = new();
    private FieldMap _layer;
    private Matrix4x4 _projection;
    private Vector2 _drawnSize;
    private Vector2? _lastPoint;
    private FieldPoint? _lastReading;
    private readonly ITerrainService _terrain;
    private readonly Func<int, int, int, bool> _buried;
    private readonly List<Tile> _tiles = new();
    private readonly record struct Tile(FieldPoint Reading, Vector4 Center, Color32 A, Color32 B, Color32 C, Color32 D, Color32 Middle);
    private readonly List<Quad> _visible = new();
    private readonly List<Quad> _marked = new();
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

    internal static Color ColorFor(FieldMap layer, int value)
    {
        if (layer == FieldMap.Air)
            return Color.Lerp(new Color32(44, 151, 189, 255), new Color32(210, 255, 249, 255), (value - 1) / 6f);
        Color low = new Color32(246, 186, 63, 255);
        Color hot = new Color32(232, 57, 34, 255);
        Color white = new Color32(255, 251, 210, 255);
        return value <= 9 ? Color.Lerp(low, hot, (value - 1) / 8f) : Color.Lerp(hot, white, (value - 9) / 6f);
    }

    internal Vector3? PeakCenter { get; private set; }
    internal Vector3? MarkerCenter { get; private set; }

    // Native terrain tint can disappear beneath roads. Project pickups at
    // the walkable deck height, including intakes high above the water.
    internal void ShowWater(IReadOnlyCollection<Vector3Int> pickups)
    {
        _layer = FieldMap.Risk;
        _visible.Clear();
        _tiles.Clear();
        _lastPoint = null;
        PeakCenter = MarkerCenter = null;
        Color32 rim = new(0, 89, 182, 245);
        Color32 center = new(93, 248, 255, 255);
        foreach (var p in pickups)
            _tiles.Add(new Tile(default, new Vector4(p.x + .5f, p.z + .05f, p.y + .5f, 1),
                rim, rim, rim, rim, center));
        style.display = pickups.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        MarkDirtyRepaint();
    }

    internal FieldPeaks Sample(FireFieldObservation field, int top, FieldMap layer)
    {
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        _layer = layer;
        if (layer == FieldMap.Heat)
        {
            _columns.SampleHeat(grid, field.Cells, top, _buried);
            _markers.SampleFire(grid, field.Cells, top, _buried);
        }
        else _columns.SampleAir(grid, field.TransportFields, top, _buried, _markers);

        _visible.Clear();
        _lastPoint = null;
        PeakCenter = MarkerCenter = null;
        _tiles.Clear();
        foreach (var cell in _columns.Readings)
            AddTile(cell, _markers.ReadingAt(cell.X, cell.Y));
        // Fuel can burn at zero residual heat. Never hide an active flame.
        if (layer == FieldMap.Heat)
            foreach (var flame in _markers.Readings)
                if (_columns.ValueAt(flame.X, flame.Y) == 0) AddTile(null, flame);
        MarkDirtyRepaint();
        return new FieldPeaks(_columns.Peak, _markers.Peak, _markers.FireAboveCutaway);

        void AddTile(FieldColumns.Reading? background, FieldColumns.Reading? marker)
        {
            var cell = background ?? marker.GetValueOrDefault();
            int x = cell.X, y = cell.Y;
            float floor = _terrain.GetTerrainHeightBelow(new Vector3Int(x, y, cell.Z));
            var center = new Vector4(x + .5f, floor + .05f, y + .5f, 1);
            // Both shortcuts target the projected tile. The hover preserves
            // the two actual sample heights even on a multi-storey farm.
            if (background.HasValue && grid.ToIndex(x, y, cell.Z) == _columns.PeakCellIndex)
                PeakCenter = (Vector3)center;
            if (marker is { } m && grid.ToIndex(x, y, m.Z) == _markers.PeakCellIndex)
                MarkerCenter = (Vector3)center;
            _tiles.Add(new Tile(new FieldPoint(background, marker), center,
                Edge(x, y + 1), Edge(x + 1, y + 1), Edge(x + 1, y), Edge(x, y), Tint(background?.Value ?? 0)));
        }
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
        color.a = value == 0 ? (byte)0 : _layer == FieldMap.Heat
            ? (byte)(60 + 8 * value) : (byte)(85 + 15 * value);
        return color;
    }

    // Hit-test the actual colored faces in reverse paint order. No picking
    // element intercepts clicks meant for buildings or the level controls.
    internal FieldPoint? Pick(Vector2 normalized)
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
        _marked.Clear();
        // Keep each allocation below UI Toolkit's 16-bit vertex limit.
        const int batch = 4096;
        for (int start = 0; start < _visible.Count; start += batch)
        {
            int count = Math.Min(batch, _visible.Count - start);
            var mesh = context.Allocate(5 * count, 12 * count);
            for (int i = 0; i < count; i++)
            {
                var q = _visible[start + i];
                if (q.Tile.Reading.Marker.HasValue) _marked.Add(q);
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
        DrawMarkers(context);
    }

    // A purple inset ring leaves the blue density sample visible. A flame
    // uses a dark rim and a bright core to stand out even on white-hot tiles.
    private void DrawMarkers(MeshGenerationContext context)
    {
        const int batch = 4096;
        bool fire = _layer == FieldMap.Heat;
        int stride = fire ? 9 : 8;
        for (int start = 0; start < _marked.Count; start += batch)
        {
            int count = Math.Min(batch, _marked.Count - start);
            var mesh = context.Allocate(stride * count, (fire ? 36 : 24) * count);
            for (int i = 0; i < count; i++)
            {
                var q = _marked[start + i];
                int level = q.Tile.Reading.Marker.GetValueOrDefault().Value;
                Vector2 center = (q.A + q.C) * .5f;
                int first = i * stride;
                if (fire)
                {
                    float r = Mathf.Max(2, (q.B - q.A).magnitude * .27f);
                    var dark = new Color32(100, 30, 9, 255);
                    var orange = new Color32(255, (byte)(62 + 16 * level), 22, 255);
                    Flame(mesh, center, r, dark);
                    Flame(mesh, center, .72f * r, orange);
                    mesh.SetNextVertex(Corner(center, new Color32(255, 254, 178, 255)));
                }
                else
                {
                    var purple = new Color32((byte)(139 + 15 * level), 74, 255, 255);
                    Ring(mesh, q, center, .96f, purple);
                    Ring(mesh, q, center, .76f, purple);
                }
                for (int side = 0; side < 4; side++)
                {
                    int a = first + side, b = first + (side + 1) % 4;
                    Triangle(mesh, a, b, b + 4);
                    Triangle(mesh, b + 4, a + 4, a);
                    if (fire) Triangle(mesh, a + 4, b + 4, first + 8);
                }
            }
        }
    }

    private static void Triangle(MeshWriteData mesh, int a, int b, int c)
    {
        mesh.SetNextIndex((ushort)a);
        mesh.SetNextIndex((ushort)b);
        mesh.SetNextIndex((ushort)c);
    }

    private static void Flame(MeshWriteData mesh, Vector2 center, float r, Color32 color)
    {
        mesh.SetNextVertex(Corner(center + new Vector2(.23f * r, -1.65f * r), color));
        mesh.SetNextVertex(Corner(center + new Vector2(.84f * r, .18f * r), color));
        mesh.SetNextVertex(Corner(center + new Vector2(0, .83f * r), color));
        mesh.SetNextVertex(Corner(center + new Vector2(-.84f * r, .18f * r), color));
    }

    private static void Ring(MeshWriteData mesh, Quad q, Vector2 center, float scale, Color32 color)
    {
        mesh.SetNextVertex(Corner(Vector2.Lerp(center, q.A, scale), color));
        mesh.SetNextVertex(Corner(Vector2.Lerp(center, q.B, scale), color));
        mesh.SetNextVertex(Corner(Vector2.Lerp(center, q.C, scale), color));
        mesh.SetNextVertex(Corner(Vector2.Lerp(center, q.D, scale), color));
    }

    private static Vertex Corner(Vector2 p, Color32 color) =>
        new() { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = color };
}
