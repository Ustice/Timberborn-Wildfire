using System.Collections;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Common;
using Timberborn.Planting;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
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
        var host = new GameObject("Marked oak");
        try
        {
            Set(spec, "<TileMesh>k__BackingField", new AssetRef<Mesh>("soil", new Lazy<Mesh>(() => tile)));
            Set(spec, "<TileMaterial>k__BackingField", new AssetRef<Material>("ash", new Lazy<Material>(() => material)));
            Set(factory, "_areaTileDrawerFactorySpec", spec);
            var levels = (ILevelVisibilityService)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                typeof(ILevelVisibilityService).Assembly.GetType("Timberborn.LevelVisibilitySystem.LevelVisibilityService", true));
            var events = new EventBus();
            events.PostLoad();
            var blocks = WalkRig.EmptyBlocks(new Vector3Int(16, 16, 10));
            var area = new FertilizerArea(factory, levels, blocks, events);
            var cell = new Vector3Int(4, 7, 2);
            var oak = Plant(host, cell);
            var storage = blocks.GetType().GetField("_blocks", BindingFlags.NonPublic | BindingFlags.Instance);
            var map = (Array3D<WorldBlock>)storage.GetValue(blocks);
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
            map.GetRefAt(cell).SetBlockObject(oak, Block.FullFrom(cell));
            events.Post(new BlockObjectSetEvent(oak));
            area.Show(grid, marks);
            area.Show(grid, marks);
            Require(Colors(oak) == 1, "Planted canopy absent or double highlighted");
            map.GetRefAt(cell).UnsetBlockObject(oak, Block.FullFrom(cell));
            events.Post(new BlockObjectUnsetEvent(oak));
            area.Show(grid, marks);
            Require(Colors(oak) == 0 && Heights().Length == 3, "Harvest left foliage or erased soil");
            map.GetRefAt(cell).SetBlockObject(oak, Block.FullFrom(cell));
            events.Post(new BlockObjectSetEvent(oak));
            marks.Add(high, true);
            area.Show(grid, marks);
            Require(Heights().SequenceEqual(new[] { 2, 2, 2, 6, 6, 6 }), "Stacked marks lost");
            Set(levels, "<MaxVisibleLevel>k__BackingField", 5);
            area.Show(grid, marks);
            Require(Heights().SequenceEqual(new[] { 2, 2, 2 }), "Cutaway leaked the upper mark");
            area.Hide();
            Require(Colors(oak) == 0 && Heights().Length == 0, "Fertilizer layer visible after exit");
            area.Show(grid, marks);
            Require(Colors(oak) == 1 && Heights().Length == 3, "Reopening the tool lost a mark");
            marks.Remove(low);
            area.Show(grid, marks);
            Require(Colors(oak) == 0 && Heights().Length == 0, "Erased plot still visible");
            Debug.Log("BENCH fertilizer area retained canopies, planting layers, cutaway, conversion and erasure");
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
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(tile);
        }
    }

    private static BlockObject Plant(GameObject host, Vector3Int plot)
    {
        var colors = (MaterialColorer)typeof(MaterialColorer).GetConstructors(
            BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke(new object[] { null, null });
        var block = Empty<BlockObject>();
        Set(block, "<CoordinatesAtBaseZ>k__BackingField", plot);
        BindWithLookups(host, new[] { typeof(EntityMaterials) }, block, new Plantable(),
            new HighlightableObject(colors, new HighlightRenderingService()));
        return block;
    }

    private static int Colors(BlockObject block)
    {
        var field = typeof(HighlightableObject).GetField("_secondaryColors", BindingFlags.NonPublic | BindingFlags.Instance);
        return ((IList)field.GetValue(block.GetComponent<HighlightableObject>())).Count;
    }
}
