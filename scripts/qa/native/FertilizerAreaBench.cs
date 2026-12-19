using Timberborn.BlueprintSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.MapStateSystem;
using Timberborn.Rendering;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.Tools;
using static Wildfire.Research.NativeBench;
using Object = UnityEngine.Object;

namespace Wildfire.Research;

// Exercise Timberborn's real tiled area mesh with a stand-in tile and material.
internal static class FertilizerAreaBench
{
    internal static void Run()
    {
        var size = new MapSize(null, null);
        Set(size, "<TerrainSize>k__BackingField", new Vector3Int(16, 16, 10));
        var factory = new AreaTileDrawerFactory(size, null);
        var type = typeof(AreaTileDrawerFactory).Assembly.GetType("Timberborn.Rendering.AreaTileDrawerFactorySpec", true);
        var spec = Activator.CreateInstance(type);
        var tile = new Mesh { vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right }, triangles = new[] { 0, 1, 2 } };
        tile.RecalculateNormals();
        var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
        try
        {
            Set(spec, "<TileMesh>k__BackingField", new AssetRef<Mesh>("soil", new Lazy<Mesh>(() => tile)));
            Set(spec, "<TileMaterial>k__BackingField", new AssetRef<Material>("ash", new Lazy<Material>(() => material)));
            Set(factory, "_areaTileDrawerFactorySpec", spec);
            var levels = (ILevelVisibilityService)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                typeof(ILevelVisibilityService).Assembly.GetType("Timberborn.LevelVisibilitySystem.LevelVisibilityService", true));
            var area = new FertilizerArea(factory, levels);
            var grid = new FireGrid(16, 16, 10);
            var marks = new FertilizerOrders();
            int low = grid.ToIndex(4, 7, 2), high = grid.ToIndex(4, 7, 6);
            marks.Add(low, true);
            marks.Add(high);
            marks.Add(grid.CellCount, true);
            Set(levels, "<MaxVisibleLevel>k__BackingField", 6);
            area.Show(grid, marks);
            var root = GameObject.Find("Wildfire.Fertilizer");
            int[] Heights() => root.GetComponentsInChildren<MeshFilter>()
                .SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v).y))
                .Select(y => Mathf.FloorToInt(y)).OrderBy(y => y).ToArray();
            Require(Heights().SequenceEqual(new[] { 2, 2, 2 }), "Legacy one-shot shown as maintained");
            marks.Add(high, true);
            area.Show(grid, marks);
            Require(Heights().SequenceEqual(new[] { 2, 2, 2, 6, 6, 6 }), "Stacked marks lost");
            Set(levels, "<MaxVisibleLevel>k__BackingField", 5);
            area.Show(grid, marks);
            Require(Heights().SequenceEqual(new[] { 2, 2, 2 }), "Cutaway leaked the upper mark");
            area.Hide();
            Require(Heights().Length == 0, "Fertilizer layer visible after exit");
            area.Show(grid, marks);
            Require(Heights().Length == 3, "Reopening the tool lost a mark");
            marks.Remove(low);
            area.Show(grid, marks);
            Require(Heights().Length == 0, "Erased plot still visible");
            Debug.Log("BENCH fertilizer area retained planting layers, cutaway, conversion and erasure");
        }
        finally
        {
            var root = GameObject.Find("Wildfire.Fertilizer");
            if (root)
            {
                foreach (var mesh in root.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(mesh.sharedMesh);
                var renderer = root.GetComponentInChildren<MeshRenderer>(true);
                if (renderer) Object.DestroyImmediate(renderer.sharedMaterial);
                Object.DestroyImmediate(root);
            }
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(tile);
        }
    }
}
