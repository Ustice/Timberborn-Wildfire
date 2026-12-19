using System.Collections;
using System.Reflection;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using Timberborn.ToolSystemUI;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Tools;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Native picker output, highlight channels and tool panel, with a small
// in-memory world in place of the GPU and the live material registry.
internal sealed class BurnMapBench : IBurnPreviewSource
{
    private readonly BurnPreviewTracer _tracer = new();
    private static readonly ushort Dry = PackedCell.Pack(8, 0, 3, 0, 1, 0);
    private readonly Guid[] _ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
    private readonly BlockObject[] _blocks = new BlockObject[6];
    private readonly ushort[] _cells = { Dry, PackedCell.SetWater(Dry, 1), 0, Dry, 0, Dry, Dry, Dry, Dry, Dry, 0, 0 };
    private int _reads;
    private bool _ready = true;
    public FireSimWind Wind { get; private set; }
    public long? FieldRevision { get; private set; } = 0;

    public BlockObject LiveBlock(Guid owner) => _blocks[Array.IndexOf(_ids, owner)];
    public BlockObject LinkedBlock(int cell) => _blocks[cell % 6];
    public BurnPreview Preview(IEnumerable<Guid> owners)
    {
        _reads++;
        if (!_ready) return null;
        return _tracer.Trace(new(6, 1, 2), _cells, owners.Select(id =>
        {
            int i = Array.IndexOf(_ids, id);
            return new IgnitionFootprint(id, 0, new[] { i, i + 6 });
        }));
    }

    internal static void Run()
    {
        var map = new BurnMapBench();
        try { map.Check(); }
        finally
        {
            foreach (var block in map._blocks)
                if (block) UnityEngine.Object.DestroyImmediate(block.GameObject);
        }
    }

    // Reuse the positioned shell and supply a distinct picker identity each time.
    private IEnumerable<BlockObject> WideDrag()
    {
        var spare = _blocks[5];
        var entity = spare.GetComponent<EntityComponent>();
        try
        {
            for (int i = 0; i <= BurnPreviewOverlay.SelectionLimit; i++)
            {
                Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
                yield return spare;
            }
        }
        finally { Set(entity, "<EntityId>k__BackingField", _ids[5]); }
    }

    private void Check()
    {
        var rendering = new HighlightRenderingService();
        var colors = (MaterialColorer)typeof(MaterialColorer).GetConstructors(
            BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke(new object[] { null, null });
        for (int i = 0; i < _blocks.Length; i++)
        {
            var block = _blocks[i] = Empty<BlockObject>();
            Set(block, "<PositionedBlocks>k__BackingField", Empty<PositionedBlocks>());
            var entity = Empty<EntityComponent>();
            Set(entity, "<EntityId>k__BackingField", _ids[i]);
            BindWithLookups(new GameObject("Tree" + i), new[] { typeof(EntityMaterials) },
                entity, block, new HighlightableObject(colors, rendering));
        }
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.Burn.NoWind"] = "calm", ["Wildfire.Burn.WindRight"] = "right {0}",
            ["Wildfire.Burn.WindLeft"] = "left {0}", ["Wildfire.Burn.Skipped"] = "skip {0}/{1}/{2}",
            ["Wildfire.Burn.Preview"] = "{0}/{1}", ["Wildfire.Burn.NoSites"] = "none",
            ["Wildfire.Burn.WetOnly"] = "wet bases {0}",
            ["Wildfire.Burn.Partial"] = "partial", ["Wildfire.Burn.Large"] = "large",
            ["Wildfire.Burn.Unavailable"] = "wait"
        });
        var overlay = new BurnPreviewOverlay(this);
        var builder = new ToolDescription.Builder("Plan");
        overlay.AddLegend(builder, loc);
        var section = builder.Build().Sections[0];
        var label = (Label)section.Section;
        var drawer = new BlockObjectSelectionDrawer(null, new RollingHighlighter(new Highlighter()), Color.red, null);
        void Draw(string expected, params BlockObject[] selection)
        {
            drawer.Draw(overlay.Update(selection), default, default, false);
            section.UpdateCallback();
            Require(label.text == expected, "Unexpected burn map legend " + label.text + " expected " + expected);
        }
        int Count(int i, string field)
        {
            var highlight = _blocks[i].GetComponent<HighlightableObject>();
            var list = typeof(HighlightableObject).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            return ((IList)list.GetValue(highlight)).Count;
        }
        int Primary(int i) => Count(i, "_primaryColors");
        int Linked(int i) => Count(i, "_secondaryColors");
        var pine = _blocks[0];
        var wet = _blocks[1];
        var house = _blocks[3];
        Draw("1/3\nskip 1/0/0\ncalm", pine, wet);
        Require(Primary(0) == 1 && Primary(1) == 0 && Linked(0) == 0 && Linked(1) == 1 && Linked(2) == 1 &&
            Linked(3) == 1 && Linked(5) == 0, "Wet tree or crown bridge misclassified");
        for (int i = 0; i < 120; i++) Draw("1/3\nskip 1/0/0\ncalm", wet, pine, wet);
        var camera = new GameObject("Burn preview view") { tag = "MainCamera" };
        try
        {
            var view = camera.AddComponent<Camera>();
            Require(Camera.main == view, "Expected the empty batch scene to use the test camera");
            Wind = new(1, 0, .73f);
            camera.transform.rotation = Quaternion.Euler(55, 0, 0);
            Draw("1/3\nskip 1/0/0\nright 73", pine, wet);
            camera.transform.rotation = Quaternion.Euler(55, 180, 0);
            Draw("1/3\nskip 1/0/0\nleft 73", pine, wet);
            Wind = FireSimWind.None;
        }
        finally { UnityEngine.Object.DestroyImmediate(camera); }
        Require(_reads == 1 && Linked(1) == 1, "Stationary pointer repeated a trace or added color layers");
        Draw("2/2\ncalm", pine, house);
        Require(Primary(3) == 1 && Linked(3) == 0, "Fuel did not become a spark on drag");
        Draw("1/3\ncalm", pine);
        Require(Primary(3) == 0 && Linked(3) == 1, "Shrinking the drag left a spark behind");
        _cells[8] = 0;
        FieldRevision++;
        Draw("1/1\ncalm", pine);
        Require(Linked(3) == 0 && Linked(2) == 0, "Removing a crown did not open a break");
        _ready = false;
        FieldRevision++;
        Draw("wait", pine);
        Require(Primary(0) == 0 && Linked(1) == 0, "Stale highlights while field unavailable");
        _ready = true;
        Draw("1/1\ncalm", pine);
        FieldRevision = null;
        Draw("wait", pine);
        Require(Primary(0) == 0 && Linked(1) == 0, "Disabled mod retained cached preview");
        FieldRevision = 2;
        Draw("1/1\ncalm", pine);
        int traces = _reads;
        drawer.Draw(overlay.Update(WideDrag()), default, default, false);
        section.UpdateCallback();
        Require(label.text == "large" && _reads == traces && Primary(0) == 0 && Linked(1) == 0,
            "Wide drag traced a partial selection or retained highlights");
        Draw("wet bases 1", wet);
        Require(Primary(0) == 0 && Linked(1) == 0, "Wet-only drag retained highlights");
        var other = new Highlighter();
        other.HighlightSecondary(wet, Color.green);
        Draw("1/1\ncalm", pine);
        Require(Linked(1) == 2, "Overwrote another tool's highlight");
        overlay.Clear();
        drawer.StopDrawing();
        section.UpdateCallback();
        Require(label.style.display.value == DisplayStyle.None && Primary(0) == 0 && Linked(1) == 1,
            "Tool exit leaked a highlight or cleared someone else's channel");
        other.UnhighlightAllSecondary();
        Debug.Log("BENCH burn map: 120 stable frames, rotating camera, wet fuel, crown bridge, gap, field loss, primary/secondary transitions and cleanup");
    }
}
