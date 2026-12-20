using Timberborn.TooltipSystem;
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Wildfire.Timberborn.Beavers.Emergency;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.CharacterNavigation;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.InventorySystem;
using Timberborn.InventorySystemUI;
using Timberborn.Goods;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;
using Timberborn.SelectionSystem;
using Timberborn.CameraSystem;
using Timberborn.CoreUI;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// A prepared district pays for a keeper through the ordinary job scheduler.
// No worker picks or forced trips. Only the explicit tank comparison spends stock.
public sealed class DistrictWatch(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, EntityRegistry entities, EntityService service, FireBellMobilization response, ILoc loc,
    ITerrainService terrain, IBlockService blocks, IThreadSafeWaterMap water, IWaterService liquid,
    NativeResourceCoordinator delivery, FireSafetyField field, EntitySelectionService selection, CameraService camera, VisualElementLoader views,
    ITooltipRegistrar tips, InformationalRowsFactory rows, WardenRouteWatch route, RecipeSpecService recipes,
    WardenStationFragment livePanel, WardenTargetSelector targets, Wildfire.Timberborn.Runtime.TimberbornFireRuntime runtime)
{
    internal void CheckMarkers(long tick) => DistrictMarkers.Check(tick, entities, loc);

    private FireBellStation bell;
    private BellWaterLedger waterLedger;
    internal void SaveWaterLedger(string path) => waterLedger?.Save(path);
    private WardenStation station;
    private readonly FoamWatch foam = File.Exists(Path.Combine(GroveDrill.Directory, "warden-foam")) ? new() : null;
    public void ObserveFoam(Action<string> save) => foam?.Observe(station, save, selection);
    private FireBrigadeWorkplace[] donors;
    private string previous;
    private bool initialized;
    private string lastConnection;
    private bool checkedBank;
    private Inventory warehouseTank;
    private long capacityTick = -1;
    private Vector3Int pondFloor;
    private bool checkedPaths;
    private bool hillBridge;
    private BellHaze haze;
    private bool watchLoaded = File.Exists(Path.Combine(GroveDrill.Directory, "warden-haze"));
    private readonly bool watch = File.Exists(Path.Combine(GroveDrill.Directory, "bell-watch"));
    private bool showReserve;
    private bool showRefill;

    // Capture the log yield a lumberjack sees. Declared wood, fire fuel and
    // current native yield can differ, particularly for disabled saplings.
    public void ObserveTimber(string path)
    {
        using var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out Cuttable tree) || tree.Yielder.YielderSpec.Yield.Id != "Log") continue;
            var yield = tree.Yielder;
            writer.WriteLine($"{entity.EntityId:D},{yield.Enabled},{yield.IsYieldRemoved},{yield.Yield.Amount},{yield.YielderSpec.Yield.Amount}");
        }
    }

    // Paired test on the disposable day-80 colony. Reproduce an already dug
    // one-tile basin at the foot of the hill before workers can accept offers.
    private void PreparePond(string mode)
    {
        var floor = mode switch
        {
            _ when WarehouseBell.HasBasin(mode) => WarehouseBell.BasinFloor,
            "crossing" or "crossing-empty" => new Vector3Int(35, 26, 3),
            "path" or "path-empty" => new Vector3Int(37, 20, 3),
            "empty" or "filled" or "stairs" or "stairs-empty" => new Vector3Int(32, 27, 2),
            _ => throw new InvalidDataException("Unknown basin preparation")
        };
        pondFloor = floor;
        var surface = floor + Vector3Int.forward;
        if (!terrain.OnGround(surface) || blocks.AnyObjectAt(surface) || water.CellIsUnderwater(surface))
            throw new InvalidDataException($"Pond site {surface} ground={terrain.OnGround(surface)} occupied={blocks.AnyObjectAt(surface)} wet={water.CellIsUnderwater(surface)}");
        foreach (var offset in new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down })
        {
            var bank = surface + offset;
            var building = blocks.GetFirstObjectWithComponentAt<BuildingAccessible>(bank);
            Debug.Log($"BANK x={bank.x} y={bank.y} z={bank.z} ground={terrain.OnGround(bank)} building={(building ? building.GetComponent<TemplateSpec>().TemplateName : "-")}");
        }
        terrain.UnsetTerrain(new HashSet<Vector3Int> { floor });
        if (!terrain.OnGround(floor)) throw new InvalidDataException("Basin floor missing");
        float fill = WarehouseBell.HasBasin(mode) ? WarehouseBell.PrepareBasin(entities, mode)
            : mode is "filled" or "stairs" or "path" or "crossing" ? .9f : 0;
        if (fill > 0) liquid.AddCleanWater(floor, fill);
        if (mode is "stairs" or "stairs-empty") AddStairs();
        Debug.Log($"DISTRICT pond={mode} x={floor.x} y={floor.y} z={floor.z}");
    }

    private void AddStairs()
    {
        var blueprint = templates.GetTemplate("Stairs.Folktails").Blueprint;
        var spec = blueprint.Specs.OfType<BlockObjectSpec>().Single();
        var position = new Vector3Int(32, 29, 3);
        // Native stairs point downhill along local +Y. Face that exit west.
        var rotation = new[] { Orientation.Cw90, Orientation.Cw270 }
            .Single(value => value.Transform(Vector3Int.up) == Vector3Int.left);
        var placement = new Placement(position, rotation, default);
        if (!validator.BlocksValid(spec, placement) || !terrain.OnGround(position + Vector3Int.left) ||
            !terrain.OnGround(position + Vector3Int.right + Vector3Int.forward))
            throw new InvalidDataException("Stairs require a clear site and both landings");
        construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
        Debug.Log($"DISTRICT stairs={rotation}");
    }

    private void ExtendPath()
    {
        // Leave every tree in the ignition sample. Cross the trench from the field road.
        ClearPlot("Kohlrabi", 68, 58, 3, 1);
        ClearPlot("RuinColumnH1", 67, 58, 1, 1, 15);
        for (var y = 58; y >= 56; y--) AddBlock("Platform.IronTeeth", new Vector3Int(67, y, 15));
        for (var x = 70; x >= 68; x--) AddBlock("Path", new Vector3Int(x, 58, 16));
        for (var y = 58; y >= 56; y--) AddBlock("Path", new Vector3Int(67, y, 16));
    }

    // Face the mill and the wheel away from one another so their power ports meet.
    // A cleared ring around the original ignition site in the pinned day-80 stand.
    // The native lottery still runs and can select a different tree.
    public void ThinPineStand()
    {
        ClearPlot("Pine", 34, 22, 1, 1, 4);
        ClearPlot("Pine", 34, 24, 1, 1, 4);
        ClearPlot("Pine", 35, 22, 1, 3, 4);
    }

    public BlockObject AddFan()
    {
        ClearPlot("Kohlrabi", 69, 55, 5, 3);
        ClearPlot("Kohlrabi", 69, 58, 4, 1);
        for (int x = 69; x <= 72; x++) AddBlock("Path", new Vector3Int(x, 58, 16));
        AddBlock("Path", new Vector3Int(70, 57, 16));
        AddBlock("LargePowerWheel.IronTeeth", new Vector3Int(73, 57, 16), Orientation.Cw180);
        return AddBlock("Wildfire.SmokeFan.IronTeeth", new Vector3Int(70, 56, 16));
    }

    public void AddGreaseFactory()
    {
        // Extend the existing path south from (70,59). Align the side
        // connections of a Large Power Wheel and a Grease Factory on the field.
        ClearPlot("Kohlrabi", 69, 55, 5, 3);
        ClearPlot("Kohlrabi", 69, 58, 4, 1);
        for (int x = 69; x <= 72; x++) AddBlock("Path", new Vector3Int(x, 58, 16));
        AddBlock("GreaseFactory.IronTeeth", new Vector3Int(70, 57, 16), Orientation.Cw180);
        AddBlock("LargePowerWheel.IronTeeth", new Vector3Int(73, 57, 16), Orientation.Cw180);
    }

    internal BlockObject AddMistTower()
    {
        ClearPlot("Carrot", 25, 24, 3, 5, 3);
        for (int x = 25; x <= 27; x++)
        {
            AddBlock("Path", new Vector3Int(x, 24, 3));
            AddBlock("Path", new Vector3Int(x, 27, 3));
        }
        var tower = AddBlock("Wildfire.MistTower.Folktails", new Vector3Int(25, 25, 3));
        tower.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        return tower;
    }

    public void AddOilMill()
    {
        ClearPlot("Carrot", 25, 24, 3, 5, 3);
        for (int x = 25; x <= 27; x++)
        {
            AddBlock("Path", new Vector3Int(x, 24, 3));
            AddBlock("Path", new Vector3Int(x, 28, 3));
        }
        AddBlock("PowerWheel.Folktails", new Vector3Int(25, 25, 3));
        AddBlock("Gristmill.Folktails", new Vector3Int(27, 27, 3), Orientation.Cw180);
    }

    public void AddHerbalist()
    {
        ClearPlot("Carrot", 22, 18, 2, 2, 3);
        AddBlock("Herbalist.Folktails", new Vector3Int(22, 19, 3), Orientation.Cw90);
    }

    public void AddShower()
    {
        ClearPlot("Carrot", 20, 22, 1, 1, 3);
        ClearPlot("Carrot", 21, 18, 1, 5, 3);
        for (int y = 18; y <= 22; y++) AddBlock("Path", new Vector3Int(21, y, 3));
        AddBlock("Shower.Folktails", new Vector3Int(20, 22, 2), Orientation.Cw270);
    }

    // From the existing road west of the forester, cross the path and
    // stockpile without deleting either. Join the hillside path at (34,27).
    private void LinkHill()
    {
        ClearPlot("Carrot", 27, 24, 1, 4, 3);
        AddBlock("Path", new Vector3Int(27, 24, 3));
        AddBlock("Stairs.Folktails", new Vector3Int(27, 25, 3), Orientation.Cw180);
        AddBlock("Platform.Folktails", new Vector3Int(27, 26, 3));
        AddBlock("Stairs.Folktails", new Vector3Int(27, 26, 4), Orientation.Cw180);
        foreach (int x in new[] { 27, 28, 32 })
            for (int z = 3; z < 5; z++) AddBlock("Platform.Folktails", new Vector3Int(x, 27, z));
        AddBlock("Path", new Vector3Int(27, 27, 5));
        AddBlock("SuspensionBridge3x1.Folktails", new Vector3Int(28, 27, 5), Orientation.Cw90);
        AddBlock("Path", new Vector3Int(32, 27, 5));
        AddBlock("Stairs.Folktails", new Vector3Int(33, 27, 4), Orientation.Cw90);
    }

    internal BlockObject AddBlock(string name, Vector3Int position, Orientation orientation = Orientation.Cw0)
    {
        var blueprint = templates.GetTemplate(name).Blueprint;
        var placement = new Placement(position, orientation, default);
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidDataException($"Invalid {name} at {position}");
        var block = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
        Debug.Log($"DISTRICT added={name} at={position}");
        return block;
    }

    private void ClearPlot(string template, int x, int y, int width, int height, int z = 16)
    {
        var occupants = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.Positioned && !b.IsPreview && b.GetComponent<TemplateSpec>().TemplateName == template)
            .Where(b => b.Coordinates.x >= x && b.Coordinates.x < x + width &&
                b.Coordinates.y >= y && b.Coordinates.y < y + height && b.Coordinates.z == z)
            .ToArray();
        if (occupants.Select(b => b.Coordinates).Distinct().Count() != width * height || occupants.Length != width * height)
            throw new InvalidDataException($"Incomplete {template} plot at ({x}, {y})");
        foreach (var item in occupants) service.Delete(item);
        Debug.Log($"DISTRICT cleared={occupants.Length} template={template}");
    }

    // Waterfalls starts without infrastructure. The two copies receive the
    // same path and twenty water. Only the workplace pause differs.
    public void PrepareWaterfalls(string mode)
    {
        var parts = mode.Split('-');
        mode = parts[0];
        if (mode is not ("active" or "paused") || parts.Length > 2 ||
            parts.Length == 2 && parts[1] is not ("gap" or "ring"))
            throw new InvalidDataException("Unknown Waterfalls preparation");
        if (parts.Length == 2)
        {
            ClearPlot("Pine", 71, 79, 1, 1, 5);
            ClearPlot("Pine", 71, 81, 1, 1, 5);
            if (parts[1] == "ring")
            {
                ClearPlot("Pine", 69, 80, 1, 1, 5);
                ClearPlot("Pine", 70, 81, 1, 1, 5);
            }
        }
        for (int x = 73; x >= 71; x--) AddBlock("Path", new Vector3Int(x, 69, 5));
        for (int y = 70; y <= 77; y++) AddBlock("Path", new Vector3Int(71, y, 5));
        for (int x = 70; x >= 69; x--) AddBlock("Path", new Vector3Int(x, 77, 5));
        AddBlock("Wildfire.WardenStation.IronTeeth", new Vector3Int(68, 74, 5));
        station = entities.Entities.Select(e => e.GetComponent<WardenStation>()).Single(s => s);
        station.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        station.Inventory.GiveExisting(new GoodAmount(WardenEquipment.WaterId, 20));
        if (mode == "paused") station.GetComponent<PausableBuilding>().Pause();
        initialized = true;
    }

    public void Prepare(string choice)
    {
        var pond = Path.Combine(GroveDrill.Directory, "pond");
        if (WarehouseBell.HasBasin(choice))
        {
            PreparePond(choice);
            warehouseTank = WarehouseBell.DrinkingWater(entities);
        }
        else if (File.Exists(pond)) PreparePond(File.ReadAllText(pond));
        hillBridge = File.Exists(Path.Combine(GroveDrill.Directory, "hill-bridge"));
        if (hillBridge) LinkHill();
        if (choice == "return")
        {
            station = entities.Entities.Select(e => e.GetComponent<WardenStation>()).Single(s => s);
            injury.Resume(entities);
            showRefill = File.Exists(Path.Combine(GroveDrill.Directory, "show-refill"));
            if (showRefill) selection.Select(station);
            initialized = true;
            return;
        }
        if (choice == "station")
        {
            var blueprint = templates.GetTemplate("Wildfire.WardenStation.IronTeeth").Blueprint;
            var near = File.Exists(Path.Combine(GroveDrill.Directory, "pine-road"));
            if (near) ExtendPath();
            ClearPlot("Kohlrabi", near ? 68 : 65, near ? 55 : 65, 3, 3);
            var orchard = near ? new Vector3Int(67, 56, 16) : new Vector3Int(66, 64, 16);
            var placement = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single(), orchard, orchard, exact: true);
            var building = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
            building.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            station = building.GetComponent<WardenStation>();
            if (!station || station.Inventory.AmountInStock(WardenEquipment.WaterId) != 0)
                throw new InvalidDataException("Expected an empty Warden station");
            foam?.Prepare(station, templates, recipes, entities, this);
            if (File.Exists(Path.Combine(GroveDrill.Directory, "reserve")))
            {
                showReserve = true;
                camera.RestoreState(new CameraState(new Vector3(66.5f, 16.5f, 66.5f), -3f, 8, 40));
                selection.Select(station);
                Debug.Log($"DISTRICT reserve={station.ReserveTarget} stock={station.Inventory.AmountInStock(WardenEquipment.WaterId)}");
            }
            initialized = true;
            return;
        }
        bool warehouse = WarehouseBell.Enabled(choice);
        if (warehouse || choice is "standby" or "prepared")
        {
            var blueprint = templates.GetTemplate("Wildfire.FireBell.Folktails").Blueprint;
            var spec = blueprint.Specs.OfType<BlockObjectSpec>().Single();
            var door = WarehouseBell.Door(choice);
            var placement = warehouse
                ? FindSite(spec, door, door, exact: true)
                : FindSite(spec, new Vector3Int(34, 23, 4), new Vector3Int(32, 12, 4));
            var tower = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
            tower.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        }
        bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
        if (File.Exists(Path.Combine(GroveDrill.Directory, "bell-haze")))
            haze = BellHaze.Install(runtime, field, bell);
        if (watch || haze != null || File.Exists(Path.Combine(GroveDrill.Directory, "repeat-bell"))) selection.Select(bell);
        donors = entities.Entities.Select(e => e.GetComponent<FireBrigadeWorkplace>())
            .Where(d => d && d.Supported).ToArray();
        if (choice == "rejoin")
        {
            waterLedger = waterTrial.StartLedger();
            if (waterLedger != null)
                waterLedger.BucketMoved += new BucketLiftWatch(terrain, blocks, water, field).Record;
            if (donors.Length != 13 || donors.Any(d => !d.Volunteers))
                throw new InvalidDataException("District participation changed during reload");
        }
        else if (donors.Length == 0 || donors.Any(d => d.Volunteers)) throw new InvalidDataException("Expected protected district");
        if (warehouse)
        {
            waterLedger = WarehouseBell.Prepare(entities, bell, choice);
            if (choice == "paper-isolated" || WarehouseBell.WatchPanel(choice)) selection.Select(bell);
        }
        if (choice is "volunteers" or "prepared" || WarehouseBell.Participates(choice))
            foreach (var donor in donors) donor.SetVolunteers(true);
        Debug.Log($"DISTRICT mode={choice} workplaces={donors.Length} opted={donors.Count(d => d.Volunteers)}");
        initialized = true;
    }

    internal BlockObject AddByRoad(string name, Vector3Int access)
    {
        var blueprint = templates.GetTemplate(name).Blueprint;
        var site = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single(), access, access);
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site);
    }

    private Placement FindSite(BlockObjectSpec spec, Vector3Int center, Vector3Int preferred, bool exact = false)
    {
        var roads = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.GetComponent<TemplateSpec>().TemplateName == "Path")
            .Select(b => b.Coordinates)
            .Where(c => exact ? c == preferred : (c - center).sqrMagnitude <= 16 * 16)
            .OrderBy(c => (c - preferred).sqrMagnitude).ToArray();
        var blocks = spec.GetBlocks();
        foreach (var access in roads)
        foreach (var orientation in new[] { Orientation.Cw90, Orientation.Cw270, Orientation.Cw180, Orientation.Cw0 })
        {
            var basis = new Placement(Vector3Int.zero, orientation, default);
            var offset = PositionedEntrance.From(blocks, spec.Entrance, basis).Coordinates;
            var placement = new Placement(access - offset, orientation, default);
            if (!validator.BlocksValid(spec, placement)) continue;
            Debug.Log($"DISTRICT site={placement.Coordinates} orientation={orientation} access={access}");
            return placement;
        }
        throw new InvalidDataException($"No valid site along {roads.Length} roads");
    }

    private static PropertyInfo Receipt(string name) => typeof(BorrowedDutyExecutor).GetProperty(name,
        BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMemberException(name);

    private static readonly PropertyInfo Intake = Receipt("WaterSourceId");
    private static readonly PropertyInfo AppliedAt = Receipt("AppliedAt");
    private static readonly PropertyInfo WaterAbort = Receipt("WaterAbortReason");
    private static readonly PropertyInfo Assigned = Receipt("ReturnAssigned");
    // Older comparison builds have no bypasses. Keep their duty traces readable.
    private static readonly PropertyInfo Bypass = typeof(BorrowedDutyExecutor).GetProperty("TakingBypass",
        BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly HashSet<Guid> bypassing = new();
    private readonly Dictionary<Guid, string> history = new();

    // Exercise the real translated fragment without changing the selected entity.
    // Reuse the live camera dependency so comparison runs can also load
    // packages predating cutaway support, which took CameraService directly.
    private readonly WardenStationFragment panel = CreatePanel(rows, loc, delivery, field, views, targets,
        typeof(WardenStationFragment).GetField("_camera", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(livePanel), tips);
    private static WardenStationFragment CreatePanel(InformationalRowsFactory rows, params object[] args)
    {
        var type = typeof(WardenStationFragment);
        if (type.GetConstructors().Single().GetParameters().Last().ParameterType == typeof(InformationalRowsFactory))
            args = args.Append(rows).ToArray();
        return (WardenStationFragment)Activator.CreateInstance(type, args);
    }

    private Label status, waterLabel, incoming;
    private Button fireButton;
    private string lastFireLabel;

    private bool configured, captured;

    private void ObserveReserve()
    {
        // Drive the visible slider, leaving stock, carrying and work decisions to Timberborn.
        if (!configured)
        {
            var slider = (PreciseSlider)typeof(WardenStationFragment)
                .GetField("_target", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(livePanel);
            if (slider?.panel == null || slider.resolvedStyle.display == DisplayStyle.None)
            {
                if (field.Revision > 1) throw new InvalidDataException("Reserve slider not attached");
                return;
            }
            if (slider.Value != 1) throw new InvalidDataException("Unexpected default reserve");
            foam?.Attach(slider.panel.visualTree);
            int requested = int.Parse(File.ReadAllText(Path.Combine(GroveDrill.Directory, "reserve")));
            slider.Q<Slider>().value = requested;
            if (station.ReserveTarget != requested) throw new InvalidDataException("Reserve slider failed");
            Debug.Log($"DISTRICT reserve={station.ReserveTarget} stock={station.Inventory.AmountInStock(WardenEquipment.WaterId)}");
            configured = true;
        }
        if (!captured && field.Revision >= 18)
        {
            captured = true;
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "reserve.png"));
        }
        if (field.Revision < 21) return;
        showReserve = false;
        selection.Unselect();
    }

    private readonly WardenInjuryWatch injury = new(camera, route);

    private void ObserveStation(long tick)
    {
        if (showReserve) ObserveReserve();
        if (showRefill && field.Revision >= 3)
        {
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "delivery.png"));
            showRefill = false;
        }
        var workers = station.Workplace.AssignedWorkers;
        var worker = workers.FirstOrDefault();
        var executor = worker?.GetComponent<WardenExecutor>();
        var equipment = worker?.GetComponent<WardenEquipment>();
        injury.Observe(tick, station, worker, executor, equipment);
        if (watchLoaded && executor?.Phase == WardenPhase.Approaching && equipment.Loaded)
        {
            watchLoaded = false;
            WardenHaze.Install(runtime, field, executor);
            route.Follow(worker, tick);
        }
        var summary = $"staff={station.Workplace.NumberOfAssignedWorkers} stock={station.Inventory.AmountInStock(WardenEquipment.WaterId)} " +
            $"fetching={station.Restocking} phase={executor?.Phase.ToString() ?? "-"} loaded={equipment?.Loaded ?? false} " +
            $"reason={executor?.ResponseReason.ToString() ?? "-"} status={station.Status}";
        if (status == null)
        {
            var root = panel.InitializeFragment();
            status = root.Q<Label>("WildfireWardenStatus");
            waterLabel = root.Q<Label>("WildfireWardenWater");
            incoming = root.Q<Label>("WildfireWardenIncoming");
            if (File.Exists(Path.Combine(GroveDrill.Directory, "waterfalls-post")))
                fireButton = root.Q<Button>("WildfireShowFire");
        }
        panel.ShowFragment(station);
        if (fireButton != null && station.Access.Accesses.Count > 0)
        {
            string label = fireButton.style.display == DisplayStyle.None ? "-" : fireButton.text;
            if (label != lastFireLabel)
                Debug.Log($"WATERFALLS panel={tick} entrance={station.Access.Accesses[0]} label={label}");
            lastFireLabel = label;
        }
        var water = waterLabel?.text ?? StationSupplies.Read(status.parent, station) +
            (incoming.style.display == DisplayStyle.None ? "" : " · " + incoming.text);
        var reading = summary + "|" + status.text + "|" + water;
        if (reading == previous) return;
        previous = reading;
        Debug.Log($"STATION_WATER tick={tick} label={water}");
        Debug.Log($"WARDEN tick={tick} {summary} panel={status.text}");
        if (executor?.Phase is WardenPhase.Applying or WardenPhase.AwaitingApplication)
        {
            var access = worker.GetComponent<Navigator>().CurrentAccessOrPosition();
            var target = (WardenTarget)typeof(WardenExecutor).GetField("_target", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(executor);
            Debug.Log($"SPRAY_POSITION tick={tick} cell={target.CellIndex} approach={target.Approach} physical={worker.Transform.position} access={access}");
        }
    }

    private readonly HashSet<Guid> crossing = new();
    private readonly BellTanks waterTrial = new(entities);

    public void Observe(long tick)
    {
        if (!initialized) return;
        if (station) { ObserveStation(tick); return; }
        if (warehouseTank != null && capacityTick != tick && tick <= 32)
        {
            capacityTick = tick;
            Debug.Log($"BELL_ROOM tick={tick} stock={warehouseTank.AmountInStock(WardenEquipment.WaterId)} free={warehouseTank.HasUnreservedCapacity(WardenEquipment.Bucket)}");
        }
        if (!checkedBank && (watch && tick == 16319 && pondFloor != default || warehouseTank != null && tick == 3))
        {
            checkedBank = true;
            BellWatch.CheckBank(response, water, field, pondFloor);
        }
        if (watch && tick == 16357 && !checkedPaths)
        {
            checkedPaths = true;
            var statusField = typeof(OwnedStructureFireStatus).GetField("_danger", BindingFlags.Instance | BindingFlags.NonPublic);
            int hot = 0, floating = 0;
            foreach (var entity in entities.Entities)
            {
                if (entity.GetComponent<TemplateSpec>()?.TemplateName != "Path" ||
                    entity.GetComponent<OwnedStructureFireStatus>() is not { } owner ||
                    statusField.GetValue(owner) is not global::Timberborn.StatusSystem.StatusToggle { IsActive: true } status) continue;
                hot++;
                if (status.StatusSpecification.ShowFloatingIcon) floating++;
            }
            Debug.Log($"BELL_PATHS hot={hot} floating={floating}");
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "path-closure.png"));
        }
        haze?.Observe(tick);
        waterTrial.Observe(tick);
        foreach (var entity in entities.Entities)
        {
            var worker = entity.GetComponent<BorrowedDutyExecutor>();
            if (!worker) continue;
            if (hillBridge)
            {
                var pos = worker.Transform.position;
                bool onDeck = pos.x >= 29 && pos.x < 32 && pos.z >= 27 && pos.z < 28 && Mathf.Abs(pos.y - 5) < .2f;
                if (onDeck && crossing.Add(worker.EntityId))
                    Debug.Log(FormattableString.Invariant($"DECK tick={tick} actor={worker.EntityId:N} phase={worker.Phase} at={pos.x:F2},{pos.z:F2},{pos.y:F2}"));
                if (!onDeck) crossing.Remove(worker.EntityId);
            }
            var escape = worker.GetComponent<WildfireCarryEmergencyExecutor>();
            var phase = escape ? escape.Phase : CarryEmergencyPhase.Inactive;
            var loaded = worker.GetComponent<WardenEquipment>().Loaded;
            if (!history.ContainsKey(worker.EntityId) && !loaded && worker.Phase == BorrowedDutyPhase.Idle &&
                phase == CarryEmergencyPhase.Inactive && WaterAbort.GetValue(worker) == null) continue;

            var location = AppliedAt.GetValue(worker) is Vector3 at
                ? $"{Mathf.FloorToInt(at.x)},{Mathf.FloorToInt(at.z)},{Mathf.FloorToInt(at.y)}" : "-";
            var state = $"phase={worker.Phase} loaded={loaded} owned={worker.NativeExecutionOwned} bound={Assigned.GetValue(worker)} " +
                $"applied={location} abort={WaterAbort.GetValue(worker) ?? "-"} escape={phase}";
            if (!history.TryGetValue(worker.EntityId, out var last) || last != state)
            {
                history[worker.EntityId] = state;
                if (watch && worker.Phase == BorrowedDutyPhase.Idle && last?.StartsWith("phase=Returning ") == true)
                {
                    var pos = worker.Transform.position;
                    Debug.Log(FormattableString.Invariant($"STOOD_DOWN tick={tick} actor={worker.EntityId:N} at={pos.x:R},{pos.y:R},{pos.z:R}"));
                }
                if (watch && loaded && worker.Phase == BorrowedDutyPhase.Returning)
                {
                    var pos = worker.Transform.position;
                    Debug.Log(FormattableString.Invariant($"TURN_BACK tick={tick} actor={worker.EntityId:N} safe={field.SafePosition(pos)} at={pos.x:R},{pos.z:R},{pos.y:R}"));
                }
                if (Intake.GetValue(worker) is Guid source)
                {
                    var pos = worker.Transform.position;
                    Debug.Log(FormattableString.Invariant($"INTAKE tick={tick} actor={worker.EntityId:N} phase={worker.Phase} source={source:D} at={pos.x:F2},{pos.z:F2},{pos.y:F2}"));
                }
                Debug.Log($"DUTY tick={tick} actor={worker.EntityId:N} {state}");
            }
            // Entering a bypass need not change phase. Do not fabricate another pickup or intake receipt.
            if (!loaded) bypassing.Remove(worker.EntityId);
            else if (worker.Phase == BorrowedDutyPhase.ApproachingFire && worker.NativeExecutionOwned &&
                     Bypass?.GetValue(worker) is true && bypassing.Add(worker.EntityId))
                Debug.Log($"BYPASS tick={tick} actor={worker.EntityId:N}");
        }

        if (bell && waterLedger != null)
        {
            var connection = WarehouseBell.Connection(bell);
            if (lastConnection != connection) Debug.Log($"BELL_LINK tick={tick} {connection}");
            lastConnection = connection;
        }
        var summary = bell
            ? $"staff={bell.Workplace.NumberOfAssignedWorkers} keeper={bell.HasKeeper} status={response.Describe(bell, loc)}"
            : "removed";
        if (summary == previous) return;
        previous = summary;
        if (!captured && bell && IsRecall(summary))
        {
            captured = true;
            Debug.Log($"BELL_RECALL tick={tick}");
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "recall.png"));
        }
        Debug.Log($"DISTRICT tick={tick} {summary}");
    }

    private bool IsRecall(string summary)
    {
        int crew = FireBellStation.BrigadeLimit;
        if (summary.EndsWith(loc.T("Wildfire.FireBell.AllReturning", crew), StringComparison.Ordinal)) return true;
        for (int loaded = 1; loaded <= crew; loaded++)
            if (summary.EndsWith(loc.T("Wildfire.FireBell.AllReturningWithWater", crew, loaded), StringComparison.Ordinal))
                return true;
        return false;
    }
}
