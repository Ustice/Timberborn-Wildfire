using System.Collections.Immutable;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Common;
using Timberborn.Gathering;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using Timberborn.TemplateSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class AshFlagBench
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(VisualElement root)
    {
        var flag = new GameObject("Gatherer Flag");
        var crop = new GameObject("Carrot");
        try { Check(root, flag, crop); }
        finally
        {
            UnityEngine.Object.DestroyImmediate(flag);
            UnityEngine.Object.DestroyImmediate(crop);
        }
    }

    private static BlockObject At(Vector3Int tile)
    {
        var part = Empty<BlockObject>();
        var placed = Empty<PositionedBlocks>();
        Set(placed, "_all", ImmutableArray.Create(Block.FullFrom(tile)));
        Set(part, "<PositionedBlocks>k__BackingField", placed);
        Set(part, "<CoordinatesAtBaseZ>k__BackingField", tile);
        return part;
    }

    private static void Check(VisualElement root, GameObject flag, GameObject crop)
    {
        var words = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        words.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.Ash.Stored"] = "Stock {0}/{1}",
            ["Wildfire.Ash.Grades"] = "Clean {0} dirty {1}",
            ["Wildfire.Ash.Empty"] = "Empty {0}",
            ["Wildfire.Ash.Protected"] = "Protected {0}",
            ["Wildfire.Ash.Range"] = "Range {0}",
            ["Wildfire.Ash.FindFertile"] = "Find {0}",
            ["Wildfire.Ash.FindTainted"] = "Clean up {0}",
            ["Wildfire.Ash.Choose"] = "Automatic"
        });
        var board = new ResponseBoard();
        var resources = new NativeResourceCoordinator();
        var runtime = board.Runtime(resources);
        var ash = new TimberbornAshFieldService();
        Set(runtime, "_ashFieldService", ash);
        var blocks = WalkRig.EmptyBlocks();
        Set(runtime, "_blocks", blocks);
        var soil = new Vector3Int(2, 3, 1);
        var plant = At(soil);
        Bind(crop, plant, Empty<Plantable>(), new LivingNaturalResource());
        var map = (Array3D<WorldBlock>)blocks.GetType().GetField("_blocks", Private).GetValue(blocks);
        map.GetRefAt(soil).SetBlockObject(plant, Block.FullFrom(soil));

        var output = new FertileAshOutput();
        var priority = new GatherablePrioritizer();
        var store = Empty<Inventory>();
        BindWithLookups(flag, new[] { typeof(AshHarvestExecutor) }, At(new(1, 3, 1)), priority, store, output, new Inventories());
        ConfigureStorage(store, Goods("FertileAsh"), StorableGood.CreateAsTakeable("FertileAsh"),
            FertileAshOutput.InventoryName, FertileAshOutput.Capacity);
        output.InitializeInventory(store);

        int bed = ResponseBoard.Grid.ToIndex(soil.x, soil.y, soil.z);
        var clean = WildfireTransportFieldState.Empty with { Ash = 2 };
        board.Air[bed] = clean.Pack();
        ash.SyncFromTransportFields(1, board.Air);
        var center = new Vector3Int(1, 3, 1);
        Require(runtime.SurveyAsh(center, null) is { Protected: 2, Fertile: 0, Tainted: 0 }, "Expected fertilizer under a living plant");
        var panel = new AshHarvestFragment(words, resources, runtime, new ResourceMarker(null, null, null, null));
        var view = panel.InitializeFragment();
        root.Add(view);
        panel.ShowFragment(output);
        bool Visible(VisualElement element) => element.style.display != DisplayStyle.None;
        string Text() => string.Join(" ", view.Query<Label>().ToList().Where(Visible).Select(x => x.text));
        Debug.Log($"BENCH ash protected visible={Visible(view)} text={Text()}");
        Require(Visible(view) && Text().Contains("Protected 2") && !view.Query<Button>().ToList().Any(Visible),
            "The flag hid the only ash or offered to harvest fertilizer");
        panel.ClearFragment();
        view.RemoveFromHierarchy();
    }
}
