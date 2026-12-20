using Timberborn.BlockSystem;
using Timberborn.Localization;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class FieldViewBench
{
    private static ITerrainService Hillside()
    {
        var size = new MapSize(null, null);
        Set(size, "<TerrainSize>k__BackingField", new Vector3Int(8, 8, 6));
        Set(size, "<TerrainSize2D>k__BackingField", new Vector2Int(8, 8));
        var indices = new MapIndexService(size);
        indices.Load();
        var terrain = Empty<TerrainMap>();
        Set(terrain, "_mapSize", size);
        Set(terrain, "_mapIndexService", indices);
        var occupied = new bool[indices.VerticalStride * 6];
        Array.Fill(occupied, true, 0, indices.VerticalStride);
        occupied[indices.CoordinatesToIndex3D(new(3, 3, 1))] = true;
        Set(terrain, "_terrainVoxels", occupied);
        var type = typeof(ITerrainService).Assembly.GetType("Timberborn.TerrainSystem.TerrainService", true);
        return (ITerrainService)Activator.CreateInstance(type, size, terrain, null, indices);
    }

    internal static void Run()
    {
        var host = new GameObject("Field view camera") { tag = "MainCamera" };
        var settings = ScriptableObject.CreateInstance<PanelSettings>();
        try
        {
            var camera = host.AddComponent<Camera>();
            camera.aspect = 16f / 9f;
            camera.orthographic = true;
            camera.orthographicSize = 7;
            Require(Camera.main == camera, "Expected the batch camera");
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            Check(camera, document.rootVisualElement);
            AshFlagBench.Run(document.rootVisualElement);
            ApproachLocatorBench.Run(document.rootVisualElement);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    private static void OverlappingPosts()
    {
        var first = new GameObject("First post");
        var second = new GameObject("Second post");
        try
        {
            var a = Post(first);
            var b = Post(second);
            // A fully covered layer has posts but no tiles to draw.
            var layer = new FireRiskView.Layer(null, FireRiskView.Check);
            layer.Begin();
            layer.NextPosts.Add(a);
            layer.NextPosts.Add(b);
            layer.Show();
            Require(layer.NextPost(null) == a && layer.NextPost(a) == b && layer.NextPost(b) == a,
                "Hidden posts did not cycle");
            layer.Begin();
            layer.NextPosts.Add(a);
            Require(layer.NextPost(a) == b, "Partial survey changed the visit order");
            Set(b, "<AddedToService>k__BackingField", false);
            Require(layer.NextPost(a) == a, "Locator visited a demolished post");
            layer.Show();
            Require(layer.Posts.Count == 1, "An unchanged tile set retained the previous list");
            layer.Hide();
            Require(layer.NextPost(null) == null, "Closed overlay retained posts");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(first);
            UnityEngine.Object.DestroyImmediate(second);
        }

        static BlockObject Post(GameObject host)
        {
            var block = Empty<BlockObject>();
            Bind(host, block);
            var state = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                typeof(BlockObject).Assembly.GetType("Timberborn.BlockSystem.BlockObjectState", true));
            SetState(state, "_state", "Finished");
            Set(block, "_blockObjectState", state);
            Set(block, "<AddedToService>k__BackingField", true);
            return block;
        }
    }

    private static void Check(Camera camera, VisualElement root)
    {
        OverlappingPosts();
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        var words = new Dictionary<string, string>();
        foreach (string name in new[] { "Heat", "Fire", "Smoke", "Contamination" })
        {
            words["Wildfire.HeatView." + name] = name;
            string prefix = "Wildfire.HeatView." + (name == "Heat" ? "" : name);
            words[prefix + "Peak"] = name + " {0}";
            words[prefix + "Empty"] = name + " clear";
        }
        words["Wildfire.HeatView.Risk"] = "Fire risk";
        foreach (var key in new[] { "Watch", "Check", "Spark", "Water" }) words["Wildfire.Risk." + key] = key;
        words["Wildfire.HeatView.Air"] = "Air";
        words["Wildfire.HeatView.FireAbove"] = "Fire above {0}";
        words["Wildfire.HeatView.Wait"] = "wait";
        words["Wildfire.HeatView.Here"] = "{0}/{1}";
        words["Wildfire.HeatView.FireHere"] = "{0}/{1}";
        words["Wildfire.HeatView.AirHere"] = "{0}/{1}/{2}";
        loc.Initialize(words);
        var grid = new FireGrid(8, 8, 7);
        var cells = new ushort[grid.CellCount];
        var air = new uint[grid.CellCount];
        static uint Plume(byte density, byte taint) => new WildfireTransportFieldState(0, density, taint, 1, 3, true).Pack();
        int At(int z) => grid.ToIndex(3, 3, z);
        cells[At(1)] = PackedCell.SetHeat(0, 15);
        cells[At(2)] = PackedCell.Pack(4, 9, 3, 0, 1, 4);
        air[At(1)] = Plume(7, 7);
        air[At(2)] = Plume(3, 2);
        air[At(4)] = Plume(6, 0);
        air[At(6)] = Plume(1, 5);
        var field = new FireFieldObservation(8, 8, 7, cells, air);
        var tiles = new FieldTiles(Hillside());
        var center = new Vector3(3.5f, 2.05f, 3.5f);
        int switches = 0;
        var visits = new List<bool>();
        var posts = new List<bool>();
        var panel = new FieldLegend(loc, visits.Add, posts.Add, () => switches++, new VisualElement());
        root.Add(panel.Root);
        var buttons = panel.Root.Query<Button>().ToList();
        Require(buttons.Count == 7, "Missing layer tabs or locator");
        var detail = panel.Root.Query<Label>().ToList().Last();
        static void Click(Button button)
        {
            using var click = EventBase<NavigationSubmitEvent>.GetPooled();
            click.target = button;
            button.SendEvent(click);
        }
        void Sample(FieldMap layer, int top, int peak, int marker, string expected)
        {
            Click(buttons[(int)layer]);
            Require(panel.Layer == layer, $"Tab failed to select {layer}");
            var peaks = tiles.Sample(field, top, panel.Layer);
            Require(peaks == new FieldPeaks(peak, marker, null), $"Wrong {layer} peak at {top}: {peaks}");
            panel.Present(peaks);
            bool heat = layer == FieldMap.Heat;
            Require(tiles.PeakCenter == center && buttons[3].text == (heat ? "Heat " : "Smoke ") + peak &&
                tiles.MarkerCenter == center && buttons[4].text == (heat ? "Fire " : "Contamination ") + marker,
                "Locator landed above the painted ground or used a stale value");
            foreach (float heading in new[] { 20f, 138f })
            {
                camera.transform.rotation = Quaternion.Euler(55, heading, 0);
                camera.transform.position = new Vector3(4, 1, 4) - camera.transform.forward * 20;
                tiles.TrackCamera();
                Vector2 point = camera.WorldToViewportPoint(center);
                Require(tiles.Pick(point) == null, "Picked a face from the previous view");
                tiles.Project(new(1920, 1080));
                var picked = tiles.Pick(point);
                panel.ShowReading(picked);
                Require(picked?.Background?.Value == peak && picked?.Marker?.Value == marker && detail.text == expected, $"Wrong {layer} pair at {point}: {detail.text}");
            }
        }

        Sample(FieldMap.Heat, 6, 9, 4, "9/2\n4/2");
        panel.Present(tiles.Sample(field, 1, panel.Layer));
        var notice = panel.Root.Query<Label>().ToList().First();
        Require(notice.text == "Fire above 2" && notice.style.display.value == DisplayStyle.Flex &&
            buttons[4].style.display.value == DisplayStyle.None, "Hidden fire reported clear or still reachable");
        Sample(FieldMap.Air, 6, 6, 5, "6/0/4\n1/5/6");
        Sample(FieldMap.Air, 4, 6, 2, "6/0/4\n3/2/2");
        Sample(FieldMap.Air, 3, 3, 2, "3/2/2");
        Array.Clear(air, 0, air.Length);
        panel.Present(tiles.Sample(field, 6, panel.Layer));
        Require(tiles.PeakCenter is null && tiles.MarkerCenter is null && tiles.Pick(camera.WorldToViewportPoint(center)) == null &&
            buttons[3].style.display.value == DisplayStyle.None && buttons[4].style.display.value == DisplayStyle.None &&
            switches == 1, "Stale peak after clearance");
        Sample(FieldMap.Heat, 6, 9, 4, "9/2\n4/2");
        Click(buttons[3]);
        Click(buttons[4]);
        Require(visits.SequenceEqual(new[] { false, true }) && switches == 2, "Locators did not respond independently");

        Click(buttons[(int)FieldMap.Risk]);
        panel.ShowRisk(true);
        var keyPanel = panel.Root.Q("WildfireRiskKey");
        Require(keyPanel.style.display.value == DisplayStyle.Flex && buttons[3].style.display.value == DisplayStyle.None &&
            buttons[4].style.display.value == DisplayStyle.None, "Fire risk retained a stale locator");
        var watch = keyPanel.Q<Button>("WildfireFindWatch");
        var check = keyPanel.Q<Button>("WildfireFindCheck");
        Require(!watch.enabledSelf && !check.enabledSelf, "Empty post buttons enabled");
        panel.ShowCoverage(0, 2);
        Require(!watch.enabledSelf && check.enabledSelf && check.text.EndsWith("2"), "Missing amber post count");
        Click(check);
        panel.ShowCoverage(1, 0);
        Require(watch.enabledSelf && !check.enabledSelf, "Stale amber count after staffing");
        Click(watch);
        Require(posts.SequenceEqual(new[] { false, true }) && visits.Count == 2, "Post locators crossed");
        Click(buttons[(int)FieldMap.Heat]);
        Require(!watch.enabledSelf && !check.enabledSelf, "Hidden post targets retained");
        Require(keyPanel.style.display.value == DisplayStyle.None, "Risk key survived a layer change");

        cells[At(2)] = PackedCell.SetHeat(cells[At(2)], 0);
        var onlyFlame = tiles.Sample(field, 6, FieldMap.Heat);
        Require(onlyFlame.Any && onlyFlame.Background == 0 && tiles.PeakCenter == null && tiles.MarkerCenter == center,
            "Active flame without heat lost its marker");
        air[At(2)] = Plume(2, 0);
        air[grid.ToIndex(5, 3, 2)] = Plume(1, 6);
        tiles.Sample(field, 6, FieldMap.Air);
        Require(tiles.PeakCenter == center && tiles.MarkerCenter?.x == 5.5f, "Both shortcuts targeted the densest smoke");
        Debug.Log("BENCH field view: heat, fire, smoke and taint on a native hillside, cutaway, camera rotation, paired hover, clearance");
    }
}
