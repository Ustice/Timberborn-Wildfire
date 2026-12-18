using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal static class WarehouseBell
{
    internal static readonly Vector3Int BasinFloor = new(95, 68, 4);

    internal static bool HasBasin(string mode) => mode is "paper-pond" or "paper-bank" or "paper-ready" or "paper-room" or "paper-dry";
    internal static bool Enabled(string mode) => HasBasin(mode) || mode is "paper-watch" or "paper-staff" or "paper-isolated";
    internal static bool Participates(string mode) => Enabled(mode) && mode != "paper-watch";

    // The last space in the district tank is reserved by a hauler. Match
    // the dry and wet tank levels. A separate 36-unit draw represents normal
    // demand before ignition. Do not free existing reservations.
    internal static float PrepareBasin(EntityRegistry entities, string mode)
    {
        if (mode is "paper-pond" or "paper-bank") return .9f;
        var tank = DrinkingWater(entities);
        int draw = mode == "paper-ready" ? 4 : 40;
        var demand = new GoodAmount(WardenEquipment.WaterId, draw);
        if (tank.AmountInStock(demand.GoodId) != 1199 || tank.UnreservedAmountInStock(demand.GoodId) < draw ||
            tank.HasUnreservedCapacity(WardenEquipment.Bucket))
            throw new InvalidDataException("Unexpected drinking water or return space");
        tank.TakeConsumed(demand);
        if (tank.AmountInStock(demand.GoodId) != 1199 - draw || !tank.HasUnreservedCapacity(WardenEquipment.Bucket))
            throw new InvalidDataException("Expected return space after the withdrawal");
        var converter = typeof(FireBellStation).Assembly.GetType("Wildfire.Timberborn.Compatibility.TimberbornWaterCreditContract", true);
        float unit = (float)converter.GetMethod("ReadNativeWaterUnit", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        if (Mathf.Abs(unit - .2f) > .00001f) throw new InvalidDataException("Unexpected bucket volume");
        return mode == "paper-dry" ? 0 : unit * 4;
    }

    internal static Inventory DrinkingWater(EntityRegistry entities) => entities.Entities.Single(e =>
            e.GetComponent<TemplateSpec>()?.TemplateName == "LargeTank.Folktails" &&
            e.GetComponent<BlockObject>().Coordinates == new Vector3Int(80, 59, 5))
            .GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile");

    // Both doors pass the native placement check. Only the eastern one belongs to the district.
    internal static Vector3Int Door(string mode) => mode == "paper-isolated" ? new(85, 72, 5) : new(95, 63, 5);

    internal static BellWaterLedger Prepare(EntityRegistry entities, FireBellStation bell, string mode)
    {
        // Free one job, never assign an individual or change their position.
        var hauling = entities.Entities.Single(e =>
            e.GetComponent<TemplateSpec>()?.TemplateName == "HaulingPost.Folktails" &&
            e.GetComponent<BlockObject>().Coordinates == new Vector3Int(83, 67, 5)).GetComponent<Workplace>();
        if (hauling.NumberOfAssignedWorkers != 5 || hauling.DesiredWorkers != 5)
            throw new InvalidDataException("Expected the five-hauler post");
        hauling.DecreaseDesiredWorkers();
        typeof(FireBellStation).GetProperty("AllowTankWater", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(bell, mode != "paper-bank");
        var ledger = new BellWaterLedger();
        foreach (var entity in entities.Entities)
        {
            if (entity.GetComponent<BorrowedDutyExecutor>() is { } worker) ledger.Volunteer(worker);
            if (entity.GetComponent<TemplateSpec>()?.TemplateName is "LargeTank.Folktails" or "SmallTank.Folktails")
                ledger.Tank(entity.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile"));
        }
        return ledger;
    }

    private static readonly bool Survey = File.Exists(Path.Combine(GroveDrill.Directory, "bank-survey"));
    internal static bool WatchPanel(string mode) => Survey || mode is "paper-staff" or "paper-watch";

    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly FieldInfo Status = typeof(FireBellPreparationFragment).GetField("_status", Private);
    private static readonly PropertyInfo Hot = typeof(OwnedStructureFireStatus).GetProperty("Dangerous", Private);
    private static readonly PropertyInfo Damaged = typeof(OwnedStructureFireStatus).GetProperty("Damaged", Private);
    private static string lastText;

    private static bool surveyed, cleared;
    internal static void ObservePanel(FireBellPreparationFragment panel, long tick, global::Timberborn.CameraSystem.CameraService camera)
    {
        if (Status.GetValue(panel) is not Label { panel: not null } label || string.IsNullOrEmpty(label.text)) return;
        if (Survey && !cleared && tick >= 3)
        {
            var root = label.panel.visualTree;
            var result = root.Q<Label>("WildfireBankResult");
            if (!surveyed)
            {
                surveyed = true;
                var button = root.Q<Button>("WildfireCheckBank");
                if (button?.panel == null || button.worldBound.width <= 0) throw new InvalidDataException("Missing bank button");
                var before = camera.Target;
                using var click = EventBase<NavigationSubmitEvent>.GetPooled();
                click.target = button;
                button.SendEvent(click);
                var pin = root.Q<VisualElement>("WildfireBankLocator");
                Debug.Log(System.FormattableString.Invariant($"BANK_SURVEY tick={tick} moved={before != camera.Target} target={camera.Target.x:F2},{camera.Target.y:F2},{camera.Target.z:F2} icon={pin?.Q<Image>()?.sprite != null} text={result.text}"));
            }
            else if (result.style.display == DisplayStyle.None && root.Q<VisualElement>("WildfireBankLocator") == null)
            {
                Debug.Log($"BANK_CLEARED tick={tick}");
                cleared = true;
            }
        }
        if (lastText == label.text) return;
        lastText = label.text;
        Debug.Log($"WAREHOUSE_PANEL tick={tick} text=" + label.text.Replace("\n", " / "));
    }

    internal static string Connection(FireBellStation bell)
    {
        var link = bell.GetComponent<DistrictBuilding>();
        var status = bell.GetComponent<OwnedStructureFireStatus>();
        var door = bell.GetComponent<BlockObject>().PositionedEntrance.Coordinates;
        return $"district={link.District != null} instant={link.InstantDistrict != null} operational={bell.Operational} " +
            $"hot={Hot.GetValue(status)} damage={Damaged.GetValue(status)} " +
            $"door={door} entrance={bell.Access.Accesses.FirstOrDefault()} unblocked={bell.Access.UnblockedSingleAccess}";
    }
}
