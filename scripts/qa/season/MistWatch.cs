#if MIST_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.BlockObjectTools;
using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.CameraSystem;
using Timberborn.UILayoutSystem;
using Timberborn.BlockSystem;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Buildings;
using Timberborn.Stockpiles;
using Timberborn.PrioritySystem;
using Timberborn.SelectionSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.TimeSystem;
using Timberborn.TemplateSystem;
using Timberborn.ToolButtonSystem;
using Timberborn.WorkSystem;
using Timberborn.BehaviorSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Automation;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Research;

public sealed partial class MistWatch(DistrictWatch district, EntityRegistry entities, FireSafetyField field,
    TimberbornFireRuntime runtime, SpeedManager speed, EntitySelectionService selection, CameraService camera,
    PlayerClock clock, MistFragment panel, ILoc loc, PreviewFactory previews, ToolButtonService buttons, UIVisibilityManager ui,
    WorkingHoursManager hours)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string modeName = File.Exists(FileAt("mist")) ? File.ReadAllText(FileAt("mist")) : "";
    public bool Active { get; } = File.Exists(FileAt("mist"));
    private MistTower tower;
    private bool loaded, emitted, paid;
    private long revision = -1;
    private int step, pulses;
    private float deadline;
    private readonly FireGrid grid = new(50, 50, 33);
    private int before, frames, picture;
    private bool protect, held, raised;
    private int staffedSteps;
    private bool repeat;
    private int budget, exposure;
    private readonly int[] road = new int[MistCurtain.Width];
    private GoodAmount reserved;
    private Inventory logs;
    private Label status;
    private bool blocked, sawBlock;
    private AirQualitySensor sensor;
    private bool automatic;
    private bool recovery;
    private VisualElement pathPanel;

    // Start with full ash on all six paths and a gatherer already carrying
    // the previous plume's fallout. Only change the flags in the control.
    private void StartRecovery(bool pause)
    {
        var flags = entities.Entities.Select(e => e.GetComponent<FertileAshOutput>()).Where(f => f).ToArray();
        if (flags.Length != 3 || !tower.Staffed) throw new InvalidDataException("Unexpected street crew");
        if (pause)
            foreach (var flag in flags) flag.GetComponent<PausableBuilding>().Pause();
    }

    private void SetUpSensor(bool connect)
    {
        automatic = connect;
        district.ClearPlot("Carrot", 26, 29, 1, 1, 3);
        sensor = district.AddBlock("Wildfire.AirQualitySensor.Folktails", new Vector3Int(26, 29, 3))
            .GetComponent<AirQualitySensor>();
        sensor.SelectMetric(AirMetric.Contamination);
        sensor.Configure(NumericComparisonMode.GreaterOrEqual, 1);
        if (automatic) tower.GetComponent<Automatable>().SetInput(sensor.GetComponent<Automator>());
    }

    private void RecordSignal()
    {
        var input = tower.GetComponent<Automatable>();
        var output = sensor.GetComponent<Automator>();
        if (automatic ? input.Input != output : input.IsAutomated)
            throw new InvalidDataException("Wrong tower wiring");
        if (sensor.Readings is not { } readings ||
            output.State != (readings.Contamination > 0 ? AutomatorState.On : AutomatorState.Off))
            throw new InvalidDataException("Invalid tower signal");
        Debug.Log($"MIST circuit={pulses} taint={readings.Contamination} signal={output.State}");
    }

    private void RecordOperator()
    {
        var worker = tower.GetComponent<Workplace>().AssignedWorkers.SingleOrDefault();
        var behavior = worker ? worker.GetComponent<BehaviorManager>() : null;
        int actor = worker ? clock.TrafficIndex(behavior) : -1;
        if (worker && actor < 0) throw new InvalidDataException("Operator absent from traffic");
        var status = TowerStatus;
        bool warning = status?.panel != null && status.worldBound.height > 0 &&
            status.resolvedStyle.display == DisplayStyle.Flex && status.text == loc.T("Wildfire.MistTower.NoEntry");
        Debug.Log($"MIST operator={pulses} tick={clock.LastTick} actor={actor} " +
            $"job={behavior?.RunningBehavior.Name ?? "-"} warning={warning}");
    }

    private Label TowerStatus => status ??= (Label)typeof(MistFragment).GetField("_status",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(panel);

    // Watch an actual path through cleanup and the next spray. The flag
    // survey totals cannot tell us what the player sees on one tile.
    private void InspectPath(FireFieldObservation data)
    {
        var tile = new Vector3Int(27, 27, 3);
        if (pulses == 2)
        {
            pathPanel = TowerStatus.panel.visualTree;
            var path = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == tile &&
                    b.GetComponent<TemplateSpec>().TemplateName == "Path");
            selection.Select(path);
        }
        if (pulses is not (5 or 58 or 69)) return;
        var ash = WildfireTransportFieldState.Unpack(data.TransportFields[grid.ToIndex(tile.x, tile.y, tile.z)]);
        var row = pathPanel.Q("WildfirePathAsh");
        bool visible = row != null && row.resolvedStyle.display == DisplayStyle.Flex && row.worldBound.height > 0;
        if (visible != (ash.Ash > 0) || visible && (!row.Q<Image>("Image").sprite ||
            row.Q<Label>("Amount").text != ash.Ash.ToString() ||
            row.Q<Label>("Name").text != loc.T("Good.ContaminatedAsh.DisplayName") || ash.AshContamination != 5))
            throw new InvalidDataException("Path panel disagrees with the contaminated fallout");
        Debug.Log($"MIST path={pulses} ash={ash.Ash} visible={visible}");
        FrameWatch.Screenshot(FileAt($"path-{pulses}.png"));
    }

    private void CheckStatus()
    {
        // The selected fragment refreshes four times per second, independently
        // of smoke. Read the displayed label between steps without forcing it.
        if (TowerStatus?.panel == null)
        {
            if (pulses > 3) throw new InvalidDataException("Missing selected tower panel");
            return;
        }
        bool visible = status.resolvedStyle.display == DisplayStyle.Flex && status.worldBound.height > 0
            && status.text == loc.T("Wildfire.MistTower.AshBlocked");
        if (visible == blocked) return;
        blocked = visible;
        Debug.Log($"MIST ashWarning={visible} sample={pulses - 1}");
        if (visible && !sawBlock) FrameWatch.Screenshot(FileAt("blocked.png"));
        sawBlock |= visible;
    }

    // A delivery from the east stockpile to the west bank gives builders a
    // reason to cross twice. Let the district assign all jobs and routes.
    private Inventory PrepareHaul()
    {
        var pile = entities.Entities.Select(e => e.GetComponent<Stockpile>())
            .Single(s => s && s.GetComponent<BlockObject>().Coordinates == new Vector3Int(29, 27, 3));
        if (pile.Inventory.AmountInStock("Log") != 0) throw new InvalidDataException("Expected empty log pile");
        district.ClearPlot("Carrot", 21, 28, 1, 1, 3);
        var dam = district.StartSite("Dam.Folktails", new Vector3Int(21, 28, 3));
        dam.GetComponent<BuilderPrioritizable>().SetPriority(Priority.VeryHigh);
        pile.Inventory.GiveProduced(new GoodAmount("Log", 20));
        return pile.Inventory;
    }

    private void CheckRaisedStreet(int stock, Action<string> checkpoint, Action quit)
    {
        if (step > 120) throw new InvalidDataException("No staffed tower refill on the repaired street");
        if (staffedSteps < 15)
        {
            int reservedWater = tower.Tank.ReservedCapacity("Water");
            if (stock != 0 || reservedWater != 0)
                throw new InvalidDataException($"Fetched water without a spray area at step {step}, stored={stock} reserved={reservedWater}");
            if (tower.Staffed) staffedSteps++;
            if (staffedSteps < 15) return;
            district.CheckAirStatus(tower, "Wildfire.MistTower.NoGround", true);
            Debug.Log("MIST raised staffed=True warning=True reserved=0");
            checkpoint("raised");
            district.RestoreMistGround();
            speed.ChangeSpeed(3);
            return;
        }
        if (stock == 0 || !tower.Staffed) return;
        if (tower.GetComponent<MistRange>().GetBlocksInRange().Single() != new Vector3Int(22, 27, 3))
            throw new InvalidDataException("Wrong ground after repairing the street");
        district.CheckAirStatus(tower, "Wildfire.MistTower.NoGround", false);
        Debug.Log($"MIST restored warning=False water={stock}");
        checkpoint("restored");
        quit();
    }

    private MistTower BuildStreet()
    {
        // The original frontage ended in carrots at x=24. Bridge one
        // channel tile to join the existing levee road and district path.
        district.ClearPlot("Carrot", 25, 24, 3, 5, 3);
        district.ClearPlot("Carrot", 21, 27, 4, 1, 3);
        district.AddBlock("Platform.Folktails", new Vector3Int(20, 27, 2));
        // Move the tower one tile west so the test crosses only the
        // new road and leaves the original path at x=28 intact.
        if (raised)
        {
            district.ClearPlot("Carrot", 24, 25, 1, 2, 3);
            district.BridgeMistStreet();
        }
        for (int x = 20; x <= 27; x++) district.AddBlock("Path", new Vector3Int(x, 27, 3));
        for (int x = 25; x <= 27; x++) district.AddBlock("Path", new Vector3Int(x, 24, 3));
        var tower = district.AddBlock("Wildfire.MistTower.Folktails", new Vector3Int(raised ? 24 : 25, 25, 3));
        tower.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        return tower.GetComponent<MistTower>();
    }

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (modeName is "return-clear" or "return-smoke") { ObserveReturn(checkpoint, quit); return; }
        if (modeName.StartsWith("hill-", StringComparison.Ordinal)) { ObserveHill(checkpoint, quit); return; }
        if (!tower)
        {
            var mode = modeName;
            hold = mode == "hold";
            refill = hold || mode is "refill" or "carry";
            carrying = mode == "carry";
            protect = mode == "reserve";
            loaded = mode == "reload" || Shift;
            repeat = mode is "reserved" or "limited" or "open" or "automatic" or "manual" or "recall";
            budget = mode switch { "limited" => 1, "open" or "automatic" or "manual" or "recall" => 3, _ => 0 };
            raised = mode == "raised";
            bool fresh = raised || mode is "street" or "reserve";
            if (mode == "builders") logs = PrepareHaul();
            tower = !fresh ? entities.Entities.Select(e => e.GetComponent<MistTower>()).Single(t => t) :
                BuildStreet();
            if (!tower) throw new InvalidDataException("No tower");
            if (protect || hold) tower.SetReserve(200);
            if (fresh && !raised) district.CheckAirPreview(previews, "Wildfire.MistTower.Folktails",
                new Vector3Int(25, 25, 3), new Vector3Int(25, 25, 4), "Wildfire.MistTower.NoGround", AirPreview.Tower);
            selection.Select(tower);
            camera.RestoreState(new CameraState(new Vector3(26, 4, 26), .4f, 6, 35));
            Debug.Log("MIST coverage " + string.Join(",", tower.GetComponent<MistRange>().GetBlocksInRange()));
            before = tower.Tank.AmountInStock("Water");
            recovery = mode is "sweep" or "clogged";
            if (loaded != tower.Cloud.Active || before != (fresh || carrying ? 0 : recovery ? 1 : 3))
                throw new InvalidDataException("Unexpected starting charge");
            if (recovery) StartRecovery(mode == "clogged");
            if (repeat)
            {
                if (before != 3 || !tower.Staffed) throw new InvalidDataException("Expected a staffed tower with three water");
                if (mode is "automatic" or "manual" or "recall") SetUpSensor(mode == "automatic");
                if (mode == "recall") tower.GetComponent<PausableBuilding>().Pause();
                if (budget < before)
                {
                    reserved = new GoodAmount("Water", before - budget);
                    tower.Tank.ReserveStock(reserved);
                }
                emitted = true;
            }
            Debug.Log($"MIST start loaded={loaded} water={before} state={tower.Cloud.Packed}");
            deadline = Time.realtimeSinceStartup + 100;
            if (Shift)
            {
                savedHours = hours.WorkedPartOfDay;
                hours.WorkedPartOfDay = 1f / 24;
            }
            if (carrying) checkpoint("restored");
            speed.ChangeSpeed(fresh || refill ? 3 : 1);
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Mist timeout");
        if (paid)
        {
            if (++picture == 10) FrameWatch.Screenshot(FileAt("spray.png"));
            if (picture == 12) FrameWatch.SetInterface(ui, true);
            if (picture == 18)
            {
                selection.Unselect();
                district.ShowBuildingGroup(buttons, "Wildfire.MistTower.Folktails");
            }
            if (picture == 29) FrameWatch.Screenshot(FileAt("water.png"));
            if (picture == 38) quit();
            return;
        }
        if (++frames == 20) FrameWatch.Screenshot(FileAt("tower.png"));
        if (repeat && budget == before && !sensor) CheckStatus();
        if (revision == field.Revision) return;
        revision = field.Revision;
        step++;
        int stock = tower.Tank.AmountInStock("Water");
        if (!tower.TryLine(out var start, out var across))
        {
            if (step > 10) throw new InvalidDataException("Missing tower frontage");
            return;
        }
        if (step == 1) Debug.Log($"MIST line={start} along={across}");
        if (refill)
        {
            ObserveRefill(start, across, stock, checkpoint, quit);
            return;
        }
        if (sensor)
        {
            // Allow the native circuit to settle before introducing smoke.
            if (step <= 4) return;
            RecordSignal();
            if (modeName == "recall")
            {
                // Recall once smoke is on the road and leave the job open
                // long enough to protect a second group of builders.
                if (pulses == 1) tower.GetComponent<PausableBuilding>().Resume();
                RecordOperator();
            }
        }
        if (logs)
        {
            if (logs.AmountInStock("Log") == 20) return;
            checkpoint("haul");
            quit();
            return;
        }
        if (raised)
        {
            CheckRaisedStreet(stock, checkpoint, quit);
            return;
        }
        if (protect && step <= 35)
        {
            if (stock > 0 || tower.Tank.ReservedCapacity("Water") > 0) throw new InvalidDataException("Refilled below the reserve");
            held |= tower.Staffed;
            if (step == 35)
            {
                if (!held) throw new InvalidDataException("No operator to test the water reserve");
                district.CheckAirStatus(tower, "Wildfire.MistTower.NoGround", false);
                Debug.Log("MIST empty on duty at reserve 200");
                tower.SetReserve(40);
            }
            return;
        }
        if (protect && emitted)
        {
            if (pulses <= 4 && (tower.Cloud.Active || stock != before)) throw new InvalidDataException("Spray bypassed reserve");
            if (pulses == 4) tower.SetReserve(40);
        }
        if (!emitted && !loaded && !recovery)
        {
            if (step % 25 == 1) Debug.Log($"MIST step={step} water={stock} present={tower.Staffed}");
            if (tower.Cloud.Active) throw new InvalidDataException("Idle spray");
            if (stock == 0 || !tower.Staffed) return;
            speed.ChangeSpeed(1);
            before = stock;
            FrameWatch.Screenshot(FileAt("ready.png"));
            if (protect) tower.SetReserve(200);
            emitted = true;
        }
        var data = IncidentWatch.ReadField(field);
        int mass = 0, fallout = 0, wet = 0, foot = 0, source = 0;
        var hazards = new WalkHazards(grid, data.Cells, data.TransportFields);
        int dose = 0;
        int bands = SmokeDose();
        for (int i = 0; i < MistCurtain.Width; i++)
        {
            var p = start + across * i;
            int lower = grid.ToIndex(p.x, p.y, p.z);
            int upper = lower + grid.Width * grid.Height;
            var floor = WildfireTransportFieldState.Unpack(data.TransportFields[lower]);
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[upper]);
            mass += gas.Smoke;
            foot += floor.Smoke;
            if (floor.Source) source++;
            if (floor.Ash > 0 && floor.AshContamination != 5) throw new InvalidDataException("Changed grade");
            fallout += floor.Ash;
            wet += PackedCell.Water(data.Cells[lower]) + PackedCell.Water(data.Cells[upper]);
            road[i] = hazards.Risk(new WalkPoint(p.x, p.y, p.z));
            if (bands > 0) dose |= Emit(data, upper, i, bands);
        }
        Debug.Log($"MIST sample={pulses} present={tower.Staffed} water={stock} state={tower.Cloud.Packed} smoke={mass} foot={foot} sources={source} ash={fallout} wet={wet} " +
            $"revision={revision} completed={clock.CompletedSteps} dose={dose} bands={bands} road={string.Join(",", road)}");
        pulses++;
        if (Shift)
        {
            if (returnedAt > 0 && pulses == returnedAt + 7) { checkpoint("final"); quit(); }
            return;
        }
        if (recovery)
        {
            if (modeName == "sweep") InspectPath(data);
            if (pulses == 61)
            {
                if (tower.Cloud.Active || stock < 1 || !tower.Staffed || mass + foot > 0)
                    throw new InvalidDataException("Street not ready for fresh smoke");
                checkpoint("swept");
                for (int i = 0; i < MistCurtain.Width; i++)
                {
                    var p = start + across * i;
                    runtime.RegisterChange(new FireSimChange(grid.ToIndex(p.x, p.y, p.z + 1),
                        SetSmoke: 4, SetSmokeContamination: 5));
                }
                speed.ChangeSpeed(1);
            }
            if (pulses == 71) { checkpoint("final"); quit(); }
            return;
        }
        if (!repeat && pulses > 20) throw new InvalidDataException("Missing spray");
        if (repeat)
        {
            if (stock < before - budget) throw new InvalidDataException("Spent reserved stock");
            exposure += mass;
            if (pulses < (sensor ? 33 : 25)) return;
            if (budget == before && !sensor) Debug.Log($"MIST panel warned={sawBlock} visible={blocked}");
            if (budget < before) tower.Tank.UnreserveStock(reserved);
            // A sustained plume can cause natural fallout even in the control.
            if (tower.Cloud.Active || (budget < before && stock != before - budget))
                throw new InvalidDataException("Unexpected cloud or debit");
            Debug.Log($"MIST repeated budget={budget} massSteps={exposure} ash={fallout} remaining={stock}");
            checkpoint("final");
            quit();
            return;
        }
        if (loaded)
        {
            if (stock != before) throw new InvalidDataException("Recharged on reload");
            if (!tower.Cloud.Active) { checkpoint("after"); quit(); }
            return;
        }
        if (paid || !tower.Cloud.Active) return;
        if (stock != before - 1 || fallout < 1) throw new InvalidDataException("Missing paid fallout");
        paid = true;
        FrameWatch.SetInterface(ui, false);
        checkpoint("paid");
        selection.Unselect();
        camera.RestoreState(new CameraState(new Vector3(26, 4, 26.6f), -4.5f, 4.5f, 28));
    }

    private bool Shift => modeName is "shift" or "shift-light";
    private float savedHours;
    private int returnedAt;

    // Allow the selected panel to refresh after the shift or a change in location.
    private void CheckShiftPanel()
    {
        if (pulses < 7) return;
        var row = TowerStatus;
        if (row?.panel == null) throw new InvalidDataException("Tower panel missing");
        bool visible = row.resolvedStyle.display == DisplayStyle.Flex && row.worldBound.height > 0;
        if (pulses == 7 && (!visible || row.text != loc.T("Wildfire.MistTower.OffDuty")))
            throw new InvalidDataException("Tower did not explain the shift break");
        if (pulses >= 15 && !tower.Staffed && (!visible || row.text != loc.T("Wildfire.MistTower.Away")))
            throw new InvalidDataException("Tower did not explain the operator's return trip");
        if (returnedAt > 0 && pulses == returnedAt + 4 && visible &&
            (row.text == loc.T("Wildfire.MistTower.Away") || row.text == loc.T("Wildfire.MistTower.OffDuty")))
            throw new InvalidDataException("Tower still reports an absent operator");
    }

    // Replay the same pulse with paid droplets, with the operator away
    // after they expire, and on the operator's first step back inside.
    private int ShiftDose()
    {
        CheckShiftPanel();
        if (pulses == 12) hours.WorkedPartOfDay = savedHours;
        if (pulses >= 12 && tower.Staffed && returnedAt == 0) returnedAt = pulses;
        Debug.Log($"MIST shift={pulses} working={hours.AreWorkingHours}");
        if (pulses is not (0 or 6) && pulses != returnedAt) return 0;
        return modeName == "shift-light" ? 3 : 4;
    }

    private int SmokeDose()
    {
        if (recovery) return 0;
        if (Shift) return ShiftDose();
        if (!repeat) return !loaded && !paid && pulses % 4 == 0 ? 3 : 0;
        if (modeName == "recall") return pulses is 0 or 2 or 4 or 20 or 22 or 24 ? 3 : 0;
        if (sensor) return pulses is 0 or 2 or 4 or 12 or 14 or 16 ? 3 : 0;
        // In still air one band dissipates per step. Build the plume,
        // then replace only what dissipates between pulses in the control.
        return pulses switch
        {
            0 or 2 or 4 => 3,
            6 or 8 or 10 => 2,
            _ => 0
        };
    }

    // A matched pair needs the same new smoke, even when a previous
    // spray left the two streets with different residual concentrations.
    private int Emit(FireFieldObservation data, int upper, int slot, int bands)
    {
        int mask = 0;
        for (int dy = -2; dy <= 2; dy++)
        {
            int at = upper + dy * grid.Width;
            if (PackedCell.Terrain(data.Cells[at]) != 0) continue;
            var air = WildfireTransportFieldState.Unpack(data.TransportFields[at]);
            if (air.Smoke != 0 && air.SmokeContamination != 5)
                throw new InvalidDataException("Cannot mix the injected smoke with another grade");
            int next = repeat || Shift ? air.Smoke + bands : bands;
            if (next > 7) throw new InvalidDataException("Cannot supply equal smoke doses");
            runtime.RegisterChange(new FireSimChange(at, SetSmoke: (byte)next, SetSmokeContamination: 5));
            mask |= 1 << (5 * slot + dy + 2);
        }
        return mask;
    }
}
#endif
