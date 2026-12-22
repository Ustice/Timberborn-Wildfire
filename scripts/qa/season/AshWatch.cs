using Timberborn.ConstructionSites;
using System;
using System.IO;
using System.Reflection;
using UnityEngine.UIElements;
using Wildfire.Core;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingsNavigation;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.SimpleOutputBuildings;
using Timberborn.SingletonSystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimbermeshAnimations;
using Timberborn.TimeSystem;
using Timberborn.StatusSystem;
using Timberborn.WorkSystem;
using Timberborn.YielderFinding;
using Timberborn.Yielding;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Use the already working gatherer in the grove colony. Leave its staff and access unchanged.
public sealed partial class AshWatch(ILoc loc, EntityRegistry entities, EntityService service, TemplateNameMapper templates,
    CameraService camera, EntitySelectionService selection, AshHarvestFragment panel, AshDepositInspector inspector, WorkingHoursManager hours,
    ConstructionFactory construction, BlockValidator validator, BlockObjectFactory factory, AshWarehouseSmoke warehouseSmoke) : IUnloadableSingleton
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "collect-ash"));
    private bool removeStumps, removedStumps;
    private bool restart, filling, settled;
    private string good = "FertileAsh";
    private AshTeamWatch team;
    private bool Survey { get; set; }
    public bool HoldAtOpening => Survey || team != null;
    private int frames, inspection;
    private float nextPanel;
    private bool checkedMarker;
    private string shown;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static StatusToggle NoWorkWarning(BlockObject flag) =>
        typeof(NothingToDoInRangeStatus).GetField("_nothingToDoInRangeStatus", Private)
            ?.GetValue(flag.GetComponent<NothingToDoInRangeStatus>()) as StatusToggle
        ?? throw new InvalidDataException("Missing Gatherer Flag range status");

    private T Control<T>(string name) => (T)typeof(AshHarvestFragment).GetField(name, Private).GetValue(panel);
    private FertileAshOutput output;
    private Inventory ordinary;
    private StatusToggle noWork, bareWarning;
    private bool? lastWarning;
    private AshHarvestExecutor[] workers;
    private AshHarvestPhase last;
    private int stock;
    private bool carried, delivered;

    public void Prepare()
    {
        var flag = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                b.GetComponent<TemplateSpec>().TemplateName == "GathererFlag.IronTeeth" &&
                b.Coordinates == new Vector3Int(59, 65, 16));
        if (flag.GetComponent<PausableBuilding>().Paused) throw new InvalidDataException("Flag paused");
        var mode = File.ReadAllText(Path.Combine(GroveDrill.Directory, "collect-ash"));
        removeStumps = mode == "stumps";
        bool defaults = mode is "clearance" or "stacked" or "capacity" or "stumps" or "ash-only" or "ordinary" or "ordinary-before" or "ordinary-return";
        mismatch = mode == "mismatch";
        Survey = mismatch || mode is "clearance" or "stacked" or "capacity" or "stumps" or "ash-only" or "survey" or "berries" or "ordinary" or "ordinary-before";
        filling = mode == "cleanup-range";
        bool cleanup = filling || mode is "cleanup" or "cleanup-return" or "berries";
        if (cleanup) good = "ContaminatedAsh";
        var ash = templates.GetTemplate(cleanup ? "ContaminatedAshField" : TimberbornFireRuntime.FertileAshFieldGatherableTemplateName)
            .Blueprint.Specs.OfType<GatherableSpec>().Single();
        stacked = mode == "stacked";
        clearance = stacked || mode == "clearance";
        capacity = mode == "capacity";
        if (capacity || mode == "ash-only")
        {
            // Model a flag with no plants, without removing live vegetation
            // from the settlement or changing the deposited ash.
            var range = flag.GetComponent<InRangeYielders>();
            range.GetYields(new System.Collections.Generic.HashSet<string>());
            var plants = (System.Collections.IList)typeof(InRangeYielders)
                .GetField("_yieldersInRange", Private).GetValue(range);
            Debug.Log($"ASH_ONLY plants={plants.Count}");
            plants.Clear();
            bareWarning = NoWorkWarning(flag);
        }
        if (mode == "survey")
        {
            // Recreate a failed plant search before the player switches to ash.
            noWork = NoWorkWarning(flag);
            flag.GetComponent<YieldStatus>().UpdateStatus(YielderSearchResult.CreateNoYielderInRange());
            if (!noWork.IsActive) throw new InvalidDataException("Plant search did not raise the no-work warning");
        }
        if (Survey)
        {
            var tiles = flag.GetComponent<BuildingTerrainRange>().GetRange();
            Debug.Log($"ASH_RANGE ground={tiles.Contains(new Vector3Int(66,51,16))} far={tiles.Contains(new Vector3Int(70,53,16))} above={tiles.Contains(new Vector3Int(65,54,17))}");
        }
        var choice = flag.GetComponent<GatherablePrioritizer>();
        restart = mode is "return" or "cleanup-return" or "survey-return" or "ordinary-return";
        if (!defaults && !restart && !filling && !mode.StartsWith("pair-")) choice.PrioritizeGatherable(ash);
        if (choice.PrioritizedGatherable != (defaults ? null : ash)) throw new InvalidDataException("Unexpected gatherer priority");
        output = flag.GetComponent<FertileAshOutput>();
        if (defaults || mode == "berries")
        {
            ordinary = flag.GetComponent<SimpleOutputInventory>().Inventory;
            ordinary.InventoryStockChanged += OnGathered;
        }
        workers = entities.Entities.Select(e => e.GetComponent<AshHarvestExecutor>()).Where(w => w).ToArray();
        if (mode is "pair" or "pair-outbound" or "pair-pending")
            team = new AshTeamWatch(entities, flag, ash, workers, mode != "pair");
        camera.RestoreState(new CameraState(new Vector3(59.5f, 16, 65.5f), .4f, 8, 60));
        selection.Select(flag);
        Debug.Log(defaults ? "ASH priority=none" : $"ASH priority={good}");
        Debug.Log($"ASH selected workers={workers.Length} stored={output.Inventory.AmountInStock(good)}");
    }

    // Haulers can clear the flag before the next dawn snapshot.
    private void OnGathered(object sender, InventoryStockChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId == "Berries")
            Debug.Log($"ASH_BERRIES amount={change.GoodAmount.Amount} stock={ordinary.AmountInStock("Berries")} type={change.StockChangeType}");
    }

    public void Unload()
    {
        if (ordinary) ordinary.InventoryStockChanged -= OnGathered;
    }

    private bool Inspect(SpeedManager speed)
    {
        if (removeStumps && inspection == 279 && InspectRoots()) return true;
        if (++inspection < 20) return true;
        if (inspection > 280 && Time.unscaledTime < nextPanel) return false;
        nextPanel = Time.unscaledTime + .2f;
        var clean = Control<Button>("_clean");
        var status = Control<Label>("_status");
        if (clean.panel == null || status.panel == null) throw new InvalidDataException("No Gatherer Flag panel");
        string label = clean.resolvedStyle.display == DisplayStyle.None ? "hidden" : clean.text;
        string text = $"{status.text} / {label} / {Control<Label>("_info").text}".Replace("\n", " / ");
        if (text != shown) Debug.Log($"ASH_PANEL {text}");
        shown = text;
        if (inspection is 36 or 116 or 196)
        {
            if (!clean.enabledInHierarchy || label == "hidden") throw new InvalidDataException("Missing locator");
            typeof(AshHarvestFragment).GetMethod("Focus", Private).Invoke(panel, new object[] { WildfireAshQuality.Fertile });
        }
        if (inspection is 30 or 110 or 190 or 270)
        {
            Debug.Log($"ASH_FOCUS frame={inspection} target={camera.Target}");
            var pin = status.panel.visualTree.Q<VisualElement>("WildfireAshLocator");
            if (inspection != 30 && (pin == null || pin.resolvedStyle.display == DisplayStyle.None ||
                pin.pickingMode != PickingMode.Ignore || !pin.Q<Image>().sprite))
                throw new InvalidDataException("Expected a visible, click-through ash marker");
            if (pin != null) Debug.Log($"ASH_PIN frame={inspection} bounds={pin.worldBound}");
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"flag-{inspection}.png"));
        }
        // A ground marker remains valid until the worker picks up the unit.
        // Earlier builds targeted a falling particle that settled on step one.
        if (!checkedMarker && inspection > 360 && (delivered || label == "hidden"))
        {
            bool pinned = status.panel.visualTree.Q<VisualElement>("WildfireAshLocator") != null;
            if (delivered && pinned) throw new InvalidDataException("Obsolete locator survived delivery");
            checkedMarker = delivered || !pinned;
            if (checkedMarker) Debug.Log("ASH_PIN retired");
        }
        if (noWork != null && inspection == 271)
        {
            var marker = Control<object>("_marker");
            var target = (Vector3)marker.GetType().GetField("_target", Private).GetValue(marker);
            var cell = new Vector3Int((int)target.x, (int)target.z, (int)target.y);
            selection.Unselect();
            typeof(AshDepositInspector).GetMethod("Inspect", Private).Invoke(inspector, new object[] { cell });
        }
        if (noWork != null && inspection == 276)
        {
            var card = status.panel.visualTree.Q("WildfireAshDeposit");
            if (card == null || card.resolvedStyle.display == DisplayStyle.None || !card.Q<Image>("Image").sprite ||
                !int.TryParse(card.Q<Label>("Amount").text, out var n) || n < 1 ||
                !card.Q<Label>("Durability").text.Contains("days") || card.worldBound.width < 260)
                throw new InvalidDataException("Loose ash was unavailable at the locator");
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "deposit.png"));
        }
        if (noWork != null && inspection == 278) selection.Select(output.GetComponent<BlockObject>());
        if (inspection == 280)
        {
            if (status.panel.visualTree.Q("WildfireAshDeposit") != null)
                throw new InvalidDataException("Deposit overlapped the next selection");
            speed.ChangeSpeed(1);
        }
        return inspection < 280;
    }

    // Inspect the actual adult model. An idle ash executor can be gathering berries instead.
    internal static void CheckPicking(AshHarvestExecutor worker)
    {
        if (worker.Phase == AshHarvestPhase.Idle) return;
        bool picking = worker.Phase is AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect;
        var clip = worker.GameObject.GetComponentInChildren<IAnimator>().AnimationName;
        if ((clip == "BeaverAdult_working") != picking)
            throw new InvalidDataException($"Ash gatherer played {clip} during {worker.Phase}");
    }

    public void Sample(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (clearance) { CheckClearance(checkpoint, speed, quit, revision); return; }
        if (mismatch) { CheckMismatch(checkpoint, speed, quit, revision); return; }
        if (capacity) { CheckCapacity(checkpoint, speed, quit, revision); return; }
        if (team != null) { team.Observe(checkpoint, speed, quit, revision); return; }
        if (Survey && Inspect(speed)) return;
        if (Survey && !settled && revision > 0)
        {
            if (revision != 1) throw new InvalidDataException("Missed first step");
            settled = true;
            checkpoint("settled");
            speed.ChangeSpeed(3);
        }
        if (removeStumps && revision >= 2)
        {
            // Two stumps over ash and a third over bare soil. Delete on
            // the disposable copy after the unrelated canopy fallout lands.
            removeStumps = false;
            foreach (var x in new[] { 72, 73, 63 })
                ClearDeadOak(x);
            removedStumps = true;
        }
        else if (removedStumps && revision >= 10)
        {
            removedStumps = false;
            checkpoint("cleared");
            speed.ChangeSpeed(3);
        }
        if (delivered && restart)
        {
            if (++frames == 14) FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "returned.png"));
            if (frames == 28) { Debug.Log("ASH returned after reload"); quit(); }
            return;
        }
        var worker = workers.SingleOrDefault(w => w && w.Phase != AshHarvestPhase.Idle);
        var phase = worker ? worker.Phase : AshHarvestPhase.Idle;
        int count = output.Inventory.AmountInStock(good);
        if (bareWarning != null && (phase != last || lastWarning != bareWarning.IsActive))
        {
            lastWarning = bareWarning.IsActive;
            Debug.Log($"ASH_ONLY revision={revision} phase={phase} stored={count} warning={lastWarning}");
        }
        if (phase == last && count == stock) return;
        if (worker) CheckPicking(worker);
        if (noWork != null)
        {
            Debug.Log($"ASH_WORK phase={phase} warning={noWork.IsActive}");
            if (phase == AshHarvestPhase.Approaching && last == AshHarvestPhase.Idle)
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "outbound.png"));
        }
        Debug.Log($"ASH phase={phase} stored={count}");
        last = phase;
        stock = count;
        if (filling)
        {
            if (phase == AshHarvestPhase.Idle && count > 14 && !delivered)
            {
                delivered = true;
                checkpoint("idle");
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "idle.png"));
                speed.ChangeSpeed(3);
            }
            return;
        }
        if (phase == AshHarvestPhase.Returning && !carried)
        {
            carried = true;
            checkpoint("carrying");
            speed.ChangeSpeed(3);
        }
        if (stock > 0 && !delivered)
        {
            delivered = true;
            checkpoint("delivered");
            if (!restart)
            {
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "deposit.png"));
                speed.ChangeSpeed(3);
            }
        }
    }

    // Check the three selections in sequence while still paused, so the
    // panel must drop the previous row even without a new fire observation.
    private VisualElement plantPanel;
    private int rootFrame;
    private bool InspectRoots()
    {
        int frame = rootFrame++;
        if (frame == 0) plantPanel = Control<Label>("_status").panel.visualTree;
        if (frame == 36)
        {
            selection.Select(output.GetComponent<BlockObject>());
            return true;
        }
        if (frame > 36) return false;
        int x = frame < 12 ? 72 : frame < 24 ? 63 : 67;
        if (frame % 12 == 0)
        {
            var plant = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                .Single(b => b && b.Positioned && !b.IsPreview && b.CoordinatesAtBaseZ == new Vector3Int(x, 52, 16)
                    && b.GetComponent<LivingNaturalResource>());
            if (plant.GetComponent<LivingNaturalResource>().IsDead != (x != 67))
                throw new InvalidDataException("Expected two dead oaks and a live kohlrabi");
            camera.RestoreState(new CameraState(new Vector3(x + .5f, 16, 52.5f), .22f, 8, 60));
            selection.Select(plant);
        }
        if (frame % 12 != 10) return true;

        var row = plantPanel.Q("WildfirePlantAsh");
        var soil = plantPanel.Q("WildfireFertilizerOrder");
        static bool Visible(VisualElement element) => element != null &&
            element.resolvedStyle.display == DisplayStyle.Flex && element.worldBound.height > 0;
        if (Visible(row) != (x == 72) || Visible(soil) != (x == 67) ||
            x == 72 && (!row.Q<Image>("Image").sprite || row.Q<Label>("Name").text != loc.T("Good.FertileAsh.DisplayName") ||
                        row.Q<Label>("Amount").text != "1") ||
            x == 67 && soil.Q<Label>().text != loc.T("Wildfire.Fertilizer.Soil", 1, 3, 3.333f.ToString("0.#")))
            throw new InvalidDataException($"Wrong ash or growth at x={x}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"root{x}.png"));
        return true;
    }

    private void ClearDeadOak(int x)
    {
        var stump = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == new Vector3Int(x, 52, 16)
                && b.GetComponent<TemplateSpec>().TemplateName == "Oak"
                && b.GetComponent<LivingNaturalResource>().IsDead);
        service.Delete(stump);
    }
}
