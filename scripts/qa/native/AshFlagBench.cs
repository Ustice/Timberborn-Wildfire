using Timberborn.BuildingsNavigation;
using System.Collections.Immutable;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Carrying;
using Timberborn.Common;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using Timberborn.ReservableSystem;
using Timberborn.TemplateSystem;
using Timberborn.YielderFinding;
using Timberborn.Yielding;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Fertilizer;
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
        var worker = new GameObject("Gatherer");
        try
        {
            CheckPlantTurn(flag, crop);
            Check(root, flag, crop, worker);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(flag);
            UnityEngine.Object.DestroyImmediate(crop);
            UnityEngine.Object.DestroyImmediate(worker);
        }
    }

    private static void CheckPlantTurn(GameObject flag, GameObject bush)
    {
        var range = new InRangeYielders(null, null);
        var ash = new TimberbornFertileAshFieldWorkplaceBehavior(null);
        Bind(flag, range, ash);
        var fruit = new Yielder(null);
        var plant = new LivingNaturalResource();
        var reserve = new Reservable();
        Bind(bush, fruit, plant, reserve);
        Set(fruit, "<Reservable>k__BackingField", reserve);
        Set(fruit, "_yield", new GoodAmount("Berries", 0));
        var plants = (List<Yielder>)typeof(InRangeYielders).GetField("_yieldersInRange", Private).GetValue(range);
        plants.Add(fruit);
        Require(ash.HasPlantTargets(), "A living bush should keep its turn");
        Set(plant, "<IsDead>k__BackingField", true);
        var search = new ClosestYielderFinder(null).FindLivingYielder(null, 1, new[] { new ReachableYielder(fruit, 1) });
        Require(search.NoYielderInRange && !ash.HasPlantTargets(), "A bare dead bush interrupted ash gathering");
        Set(fruit, "_yield", new GoodAmount("Berries", 1));
        Require(ash.HasPlantTargets(), "A remaining yield should keep its turn");
        reserve.Reserve();
        Require(!ash.HasPlantTargets(), "Berries already claimed by another worker interrupted ash gathering");
        reserve.Unreserve();
        Require(ash.HasPlantTargets(), "A released claim should restore the plant turn");
        plants.Clear();
        Require(!ash.HasPlantTargets(), "Clearing a bush left a stale plant turn");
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

    private static GatherableSpec Choice(string name)
    {
        var blueprint = new Blueprint(name, new ComponentSpec[] { new GatherableSpec(),
            new TemplateSpec { TemplateName = name } }, ImmutableArray<Blueprint>.Empty);
        return blueprint.GetSpec<GatherableSpec>();
    }

    private static void Check(VisualElement root, GameObject flag, GameObject crop, GameObject worker)
    {
        var words = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        words.Initialize(new Dictionary<string, string>
        {
            ["Carrying.Carry"] = "Carrying: {0}",
            ["Wildfire.Fertilizer.Carried"] = "{0} × Fertile ash",
            ["Wildfire.Ash.Stored"] = "Stock {0}/{1}",
            ["Wildfire.Ash.Full"] = "Mixed {0}/{1}",
            ["Wildfire.Ash.FullFertile"] = "Fertile {0}/{1}",
            ["Wildfire.Ash.FullTainted"] = "Tainted {0}/{1}",
            ["Wildfire.Ash.FullHelp"] = "Store either",
            ["Wildfire.Ash.FullFertileHelp"] = "Store fertile",
            ["Wildfire.Ash.FullTaintedHelp"] = "Store tainted",
            ["Wildfire.Ash.Grades"] = "Clean {0} dirty {1}",
            ["Wildfire.Ash.Range"] = "Range",
            ["Wildfire.Ash.FindFertile"] = "Find {0}",
            ["Wildfire.Ash.FindTainted"] = "Clean up {0}",
            ["Wildfire.Ash.Choose"] = "Automatic",
            ["Wildfire.Ash.NoFertile"] = "No fertile ash",
            ["Wildfire.Ash.NoTainted"] = "No dirty ash",
            ["Wildfire.Ash.PlantsFirst"] = "Plants first",
            ["Wildfire.Ash.Reserved"] = "Reserved {0}"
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

        var gatherer = new GathererFlag();
        Set(gatherer, "_allowedGatherables", new HashSet<string> { "FertileAshField", "ContaminatedAshField" });
        var output = new FertileAshOutput();
        var priority = new GatherablePrioritizer();
        var store = Empty<Inventory>();
        var building = Empty<EntityComponent>();
        SetState(building, "_entityState", "Initialized");
        var range = new BuildingTerrainRange(null, null, null);
        var tiles = (HashSet<Vector3Int>)typeof(BuildingTerrainRange).GetField("_range", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(range);
        tiles.Add(soil);
        tiles.Add(new Vector3Int(3, 3, 1));
        BindWithLookups(flag, new[] { typeof(AshHarvestExecutor) }, building, At(new(1, 3, 1)), range,
            priority, gatherer, store, output, new Inventories());
        var goods = Goods("FertileAsh", "ContaminatedAsh");
        PrepareStorage(store, goods);
        new FertileAshOutputInitializer(new InventoryInitializerFactory(goods)).Initialize(output, store);
        output.PostInitializeEntity();
        output.OnEnterFinishedState();

        int bed = ResponseBoard.Grid.ToIndex(soil.x, soil.y, soil.z);
        var clean = WildfireTransportFieldState.Empty with { Ash = 2 };
        board.Air[bed] = clean.Pack();
        ash.SyncFromTransportFields(1, board.Air);
        var center = new Vector3Int(1, 3, 1);
        Require(runtime.SurveyAsh(center, range.GetRange(), output.Allowed, null) is { Protected: 2, Fertile: 0, Tainted: 0 }, "Expected fertilizer under a living plant");
        var panel = new AshHarvestFragment(words, resources, runtime, new ResourceMarker(null, null), Tips(words), null);
        var view = panel.InitializeFragment();
        root.Add(view);
        panel.ShowFragment(output);
        bool Visible(VisualElement element) => element.style.display != DisplayStyle.None;
        string Text() => string.Join(" ", view.Query<Label>().ToList().Where(Visible).Select(x => x.text));
        Debug.Log($"BENCH ash protected visible={Visible(view)} text={Text()}");
        Require(!Visible(view) && !view.Query<Button>().ToList().Any(Visible),
            "Fertilizer alone opened the ash panel");

        string Refresh()
        {
            Set(panel, "_next", 0f);
            panel.UpdateFragment();
            return Visible(view) ? Text().Replace("\n", " / ") : "";
        }
        var loose = ResponseBoard.Grid.ToIndex(3, 3, 1);
        board.Air[loose] = (clean with { Ash = 1 }).Pack();
        ash.SyncFromTransportFields(2, board.Air);
        Require(Refresh() == "Stock 0/20" && panel.StorageTip().Contains("Automatic") && view.Query<Button>().ToList().Single(Visible).text == "Find 1",
            "Loose and protected ash must be separate");
        var otherCenter = new Vector3Int(3, 2, 1);
        Require(runtime.SurveyAsh(otherCenter, range.GetRange(), output.Allowed, null) is { Fertile: 1, Protected: 2 },
            "Moving the flag within an identical terrain range changed the count");
        tiles.Remove(new Vector3Int(3, 3, 1));
        Require(Refresh() == "", "A deposit outside the current terrain range remained visible");
        tiles.Add(new Vector3Int(3, 3, 1));
        Require(Refresh() == "Stock 0/20", "A newly accessible deposit remained hidden");
        // A warehouse accepting the requested grade cannot clear a flag
        // already filled with the other one. Check both orders and a mix.
        priority.PrioritizeGatherable(Choice("FertileAshField"));
        store.GiveProduced(new GoodAmount("ContaminatedAsh", 20));
        Require(Refresh() == "Tainted 20/20" && panel.StorageTip().Contains("Store tainted"), "Wrong full flag grade");
        store.TakeConsumed(new GoodAmount("ContaminatedAsh", 1));
        Require(Refresh() == "Stock 19/20" && !panel.StorageTip().Contains("Store tainted"), "Stale full warning");
        store.GiveProduced(new GoodAmount("FertileAsh", 1));
        Require(Refresh() == "Mixed 20/20" && panel.StorageTip().Contains("Store either"), "Lost mixed stock");
        store.TakeConsumed(new GoodAmount("ContaminatedAsh", 19));
        store.GiveProduced(new GoodAmount("FertileAsh", 19));
        priority.PrioritizeGatherable(Choice("ContaminatedAshField"));
        Require(Refresh() == "Fertile 20/20" && panel.StorageTip().Contains("Store fertile"), "Stale priority warning");
        store.TakeConsumed(new GoodAmount("FertileAsh", 20));
        priority.PrioritizeGatherable(Choice("BlueberryBush"));
        Require(Refresh() == "Stock 0/20" && panel.StorageTip().Contains("Plants first"), "Stale automatic order");
        priority.PrioritizeGatherable(Choice("ContaminatedAshField"));
        Require(Refresh().Contains("No dirty ash") && !panel.StorageTip().Contains("Plants first"), "Stale berry order");
        priority.PrioritizeGatherable(null);
        Require(Refresh() == "Stock 0/20" && panel.StorageTip().Contains("Automatic"), "Did not resume automatic gathering");

        // The stock stays at zero until physical deposit. Supply the
        // collection receipt here and exercise the same native cargo.
        var cycle = new AshHarvestCycle();
        var hands = Empty<GoodCarrier>();
        var reserver = Empty<GoodReserver>();
        var bag = new FertilizerSatchel(resources);
        var stock = Empty<Inventory>();
        BindWithLookups(worker, new[] { typeof(global::Timberborn.WorkSystem.Worker), typeof(BorrowedDutyExecutor) },
            hands, reserver, bag, stock, new Inventories(), Empty<EntityComponent>());
        ConfigureStorage(stock, goods, "FertileAsh", FertilizerSatchel.InventoryName);
        bag.InitializeInventory(stock);
        var equipment = new BrigadeDutyFragment(words, new BrigadeMarkers(null), NativeBench.Tips(words));
        var panelHost = new VisualElement();
        var freight = new Label("Carrying: nothing") { name = "GoodCarrierFragment" };
        panelHost.Add(freight);
        var equipmentRow = equipment.InitializeFragment();
        panelHost.Add(equipmentRow);
        root.Add(panelHost);
        equipment.ShowFragment(hands);
        Require(equipmentRow.style.display == DisplayStyle.None, "Empty satchel showed work narration");
        stock.GiveExisting(FertilizerSatchelStock.Unit);
        equipment.UpdateFragment();
        Require(freight.style.visibility == Visibility.Hidden &&
            equipmentRow.Q<Label>("WildfireSatchelCargo").text == "Carrying: 1 × Fertile ash",
            "Loaded satchel reported empty hands");
        equipment.ClearFragment();
        Require(freight.style.visibility != Visibility.Hidden, "Deselection left the cargo hidden");
        equipment.ShowFragment(hands);
        stock.TakeExisting(FertilizerSatchelStock.Unit);
        equipment.UpdateFragment();
        Require(equipmentRow.style.display == DisplayStyle.None && freight.style.visibility != Visibility.Hidden,
            "Applying fertilizer left stale cargo");
        var cargo = new AshHarvestCargo(hands, reserver, resources, cycle);
        // Ash on a crop can change grade. Cleanup is still possible.
        board.Air[loose] = 0;
        ash.SyncFromTransportFields(3, board.Air);
        Require(Refresh() == "" && !view.Query<Button>().ToList().Any(Visible),
            "Kept a loose deposit after it washed out");
        board.Air[bed] = (clean with { AshContamination = 4 }).Pack();
        ash.SyncFromTransportFields(4, board.Air);
        Require(Refresh() == "Stock 0/20" && panel.StorageTip().Contains("Automatic") && !Text().Contains("Protected") &&
            view.Query<Button>().ToList().Single(Visible).text == "Clean up 2", "Protected contaminated ash");
        // A native reservation callback can commit unrelated stock before
        // ReserveCapacity records the new slot on the gatherer.
        stock.GiveExisting(FertilizerSatchelStock.Unit);
        void ClaimStock(object sender, InventoryChangedEventArgs args)
        {
            store.InventoryChanged -= ClaimStock;
            reserver.ReserveExactStockAmount(stock, FertilizerSatchelStock.Unit);
        }
        store.InventoryChanged += ClaimStock;
        Require(!cargo.TryReserve(store, cycle.Begin) && cycle.Phase == AshHarvestPhase.Idle &&
            !reserver.HasReservedCapacity && reserver.HasReservedStock && !Refresh().Contains("Reserved"),
            "Competing stock started an ash trip or was lost on cancellation");
        reserver.UnreserveStock();
        stock.TakeExisting(FertilizerSatchelStock.Unit);

        cycle.SelectDeposit(bed, 4);
        Require(cargo.TryReserve(store, cycle.Begin) && Refresh().Contains("Reserved 1"), "Missing cleanup trip");
        cycle.Arrived(true);
        cycle.Advance(.1f);
        // Both grades fit in this flag. A fertile receipt still cannot use
        // the slot reserved for a contaminated unit.
        var otherTrip = new AshHarvestCycle();
        otherTrip.Restore((int)AshHarvestPhase.ReadyToCollect, 0);
        var fertile = new AshHarvestCargo(hands, reserver, resources, otherTrip);
        bool rejected = false;
        try { fertile.Receive(0); }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected && reserver.HasReservedCapacity, "Wrong grade released the cleanup reservation");
        resources.TransferInventory(fertile.ReleaseReservation);
        Require(!fertile.TryReserve(store) && reserver.HasReservedCapacity &&
            reserver.CapacityReservation.GoodAmount.GoodId == "ContaminatedAsh",
            "Cancellation or rerouting took another trip's slot");
        cargo.Receive(0);
        Require(!Refresh().Contains("Reserved") && store.IsEmpty && !hands.IsCarrying, "Phantom cleanup receipt");

        cycle.SelectDeposit(loose, 0);
        board.Air[bed] = 0;
        board.Air[loose] = (clean with { Ash = 1 }).Pack();
        ash.SyncFromTransportFields(5, board.Air);
        Require(cargo.TryReserve(store, cycle.Begin), "No ash reservation");
        cycle.Arrived(true);
        cycle.Advance(.1f);
        cargo.Receive(1);
        equipment.UpdateFragment();
        Require(freight.style.visibility != Visibility.Hidden && equipmentRow.style.display == DisplayStyle.None,
            "Real gatherer cargo was hidden");
        equipment.ClearFragment();
        panelHost.RemoveFromHierarchy();
        board.Air[loose] = 0;
        ash.SyncFromTransportFields(6, board.Air);
        priority.PrioritizeGatherable(Choice("ContaminatedAshField"));
        Require(Refresh().Contains("No dirty ash"), "Fertile pickup hid missing contaminated ash");
        Require(ReferenceEquals(reserver.CapacityReservation.Inventory, store), "Changing priority lost the reserved flag");
        priority.PrioritizeGatherable(Choice("FertileAshField"));
        var carrying = Refresh();
        Debug.Log("BENCH ash incoming " + carrying);
        Require(carrying.Contains("Stock 0/20") && carrying.Contains("Reserved 1") && !carrying.Contains("No fertile ash") && cargo.IsOwnedUnit &&
            !view.Query<Button>().ToList().Any(Visible), "Last pickup disappeared or counted as stock");
        Require(cargo.TryDeposit() && !hands.IsCarrying, "Lost native ash deposit");
        Require(Refresh().Contains("No fertile ash"), "Depletion warning did not return after delivery");
        priority.PrioritizeGatherable(null);
        var delivered = Refresh();
        Require(delivered == "Stock 1/20" && panel.StorageTip().Contains("Clean 1 dirty 0"), "Stale reservation");
        Debug.Log("BENCH ash delivered " + delivered);
        // Model the interval between harvest and replanting. No living
        // plant protects this tile. Only the worked unit is unavailable.
        ash.RecordApplication(loose);
        board.Air[loose] = (clean with { Ash = 1 }).Pack();
        ash.SyncFromTransportFields(7, board.Air);
        Require(!runtime.IsAshAvailable(loose, 0) && runtime.SurveyAsh(center, range.GetRange(), output.Allowed, null) is { Protected: 1, Fertile: 0 },
            "Worked ash became collectible between plantings");
        board.Air[loose] = clean.Pack();
        ash.SyncFromTransportFields(8, board.Air);
        Require(runtime.IsAshAvailable(loose, 0) && runtime.SurveyAsh(center, range.GetRange(), output.Allowed, null) is { Protected: 1, Fertile: 1 },
            "Fresh fallout on fertilized soil was hidden");
        board.Air[loose] = (clean with { Ash = 1, AshContamination = 4 }).Pack();
        ash.SyncFromTransportFields(9, board.Air);
        Require(runtime.IsAshAvailable(loose, 4) && runtime.SurveyAsh(center, range.GetRange(), output.Allowed, null) is { Protected: 0, Tainted: 1 },
            "Tainted soil could not be cleaned");
        panel.ClearFragment();
        view.RemoveFromHierarchy();
    }
}
