#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.ToolButtonSystem;
using Timberborn.Buildings;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Carrying;
using Timberborn.Coordinates;
using Timberborn.ConstructionSites;
using Timberborn.InventorySystem;
using Timberborn.CameraSystem;
using Timberborn.UILayoutSystem;
using Timberborn.SelectionSystem;
using Timberborn.EntitySystem;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using Timberborn.TimeSystem;
using Timberborn.TemplateSystem;
using Timberborn.MechanicalSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Fan;

namespace Wildfire.Research;

public sealed partial class FanWatch(DistrictWatch district, EntityRegistry entities, FireSafetyField field,
    TimberbornFireRuntime runtime, SpeedManager speed, EntitySelectionService selection, CameraService camera,
    PlayerClock clock, PreviewFactory previews, ToolButtonService buttons, WardenRouteWatch route, UIVisibilityManager ui,
    FanFragment panel)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("fan"));
    private SmokeFan fan, parked;
    private string mode;
    private long revision = -1;
    private int frame, step, sample, coast, reach;
    private readonly Vector3Int[] air = new Vector3Int[FanDraft.Reach];
    private readonly int[] road = new int[4];
    private Transform rotor;
    private Quaternion previous;
    private const int PulseSample = 8;
    private bool stopped;
    private float reopenedAt;
    private Workplace wheelPost;
    private Worker[] crew;
    private byte grade;
    private float deadline;
    private ConstructionSite dam;
    private GoodCarrier[] carriers;

    private void PrepareDelivery()
    {
        // Keep the upwind source at (68,58) clear. The yard is just
        // beyond the turn from the outlet path into the fan's street.
        var site = district.StartSite("Dam.IronTeeth", new Vector3Int(69, 57, 16));
        site.GetComponent<BuilderPrioritizable>().SetPriority(Priority.VeryHigh);
        dam = site.GetComponent<ConstructionSite>();
        carriers = entities.Entities.Select(e => e.GetComponent<GoodCarrier>()).Where(c => c).ToArray();
    }

    private bool Approaching(GoodCarrier carrier)
    {
        if (!carrier || !carrier.IsCarrying || carrier.CarriedGood.GoodAmount.GoodId != "Log") return false;
        var position = Vector3Int.FloorToInt(carrier.Transform.position);
        return position.x >= 65 && position.z >= 62 &&
            carrier.GetComponent<GoodReserver>().CapacityReservation.Inventory == dam.Inventory;
    }

    public void Observe(Action<string> checkpoint, Action quit)
    {
        mode ??= File.ReadAllText(FileAt("fan"));
        if (mode is "updraft" or "reload-updraft" or "reload-level") { ObserveDirection(checkpoint, quit); return; }
        if (mode.StartsWith("vent-", StringComparison.Ordinal)) { ObserveVent(checkpoint, quit); return; }
        if (++frame == 1)
        {
            fan = mode is "wheel" or "blocked" or "share" or "wire" ? BuildStreet() :
                entities.Entities.Select(e => e.GetComponent<SmokeFan>()).Single(t => t);
            if (!fan) throw new InvalidDataException("No smoke fan");
            if (mode == "builders") PrepareDelivery();
            if (NearFan)
            {
                // Keep the original on the shaft to feed the adjacent fan.
                parked = fan;
                parked.GetComponent<PausableBuilding>().Pause();
                fan = district.AddBlock("Wildfire.SmokeFan.IronTeeth", new Vector3Int(69, 56, 16)).GetComponent<SmokeFan>();
            }
            if (WarehouseFire && mode != "reload-fire")
            {
                district.ClearPlot("Kohlrabi", 68, 58, 1, 1);
                district.AddBlock("SmallWarehouse.IronTeeth", new Vector3Int(68, 58, 16), Orientation.Cw90);
            }
            var wheel = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "LargePowerWheel.IronTeeth");
            wheel.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            stopped = mode.StartsWith("stop", StringComparison.Ordinal);
            grade = WarehouseFire || mode.EndsWith("-clean", StringComparison.Ordinal) ? (byte)0 : (byte)5;
            if (mode is not ("wheel" or "blocked" or "share" or "resume" or "wire"))
            {
                // Pausing the wheel releases its crew, changing traffic
                // on the street under test. Pause only the fan in the control.
                wheelPost = wheel.GetComponent<Workplace>();
                crew = wheelPost.AssignedWorkers.ToArray();
                if (crew.Length == 0) throw new InvalidDataException("Wheel is unstaffed");
                if (stopped) fan.GetComponent<PausableBuilding>().Pause();
            }
            if (mode is "share" or "resume" or "wire" or "auto-wide" or "taint-wide" or "fixed-wide"
                or "auto-fire" or "high-fire" or "fixed-fire" or "pulse-fire" or "reload-fire")
            {
                drive = wheel.GetComponent<PausableBuilding>();
                load = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "Numbercruncher.IronTeeth")
                    .GetComponent<MechanicalNode>();
                startingCredit = fan.Draft.Remainder;
                if (drive.Paused != (mode == "resume")) throw new InvalidDataException("Wrong saved wheel state");
                if (mode is not ("share" or "resume")) ConnectSensor();
            }
            if (mode == "wheel") district.CheckAirPreview(previews, "Wildfire.SmokeFan.IronTeeth",
                new Vector3Int(70, 56, 16), new Vector3Int(70, 55, 16), "Wildfire.SmokeFan.NoOutlet", AirPreview.Fan);
            selection.Select(fan);
            camera.RestoreState(new CameraState(new Vector3(70.5f, 16, 57), .5f, 6, 39));
            rotor = fan.Transform.Find("#Finished/Rotor");
            if (!rotor) throw new InvalidDataException("Missing fan rotor");
            Debug.Log($"FAN start credit={fan.Draft.Remainder} rotor={rotor.position}");
            speed.ChangeSpeed(mode is "wheel" or "blocked" or "builders" or "wire" ? 3 : 1);
            deadline = Time.realtimeSinceStartup + 130;
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Fan timeout");
        if (frame == 30) FrameWatch.Screenshot(FileAt("wheel.png"));
        if (coast != 0)
        {
            if (++coast == 14)
            {
                if (fan.GetComponent<FanOutletMarker>().Outlet.HasValue)
                    throw new InvalidDataException("Fan outlet still marked after deselection");
                FrameWatch.Screenshot(FileAt("fan.png"));
            }
            if (coast == 15) FrameWatch.SetInterface(ui, true);
            if (coast == 17) district.ShowBuildingGroup(buttons, "Wildfire.SmokeFan.IronTeeth");
            if (coast == 28) FrameWatch.Screenshot(FileAt("power.png"));
            if (coast == 36) quit();
            return;
        }
        if (revision == field.Revision) return;
        revision = field.Revision;
        step++;
        var node = fan.GetComponent<MechanicalNode>();
        if (step % 15 == 1) Debug.Log($"FAN step={step} power={fan.Power} input={node.Actuals.PowerInput} efficiency={node.PowerEfficiency}");
        if (mode == "wire")
        {
            WaitForDelivery(node, checkpoint, quit);
            return;
        }
        if (drive && !sensor)
        {
            WatchSharedShaft(node, checkpoint, quit);
            return;
        }
        if (mode is "wheel" or "blocked")
        {
            if (fan.Power != FanDraft.FullPower || frame < 32) return;
            if (mode == "blocked" && reopenedAt == 0)
            {
                district.CheckAirStatus(fan, "Wildfire.SmokeFan.NoOutlet", true);
                if (fan.GetComponent<FanOutletMarker>().Outlet.HasValue || fan.GetComponent<FanRange>().Trace(air) != 0)
                    throw new InvalidDataException("Blocked fan still has an outlet");
                Debug.Log($"FAN blocked power={fan.Power} warning=True");
                district.ClearPlot("Wildfire.SmokeFan.IronTeeth", 70, 57, 1, 1);
                district.AddBlock("Path", new Vector3Int(70, 57, 16));
                reopenedAt = Time.unscaledTime;
                return;
            }
            if (Time.unscaledTime - reopenedAt < .5f) return;
            district.CheckAirStatus(fan, "Wildfire.SmokeFan.NoOutlet", false);
            TraceOutlet();
            if (fan.GetComponent<FanOutletMarker>().Outlet != air[reach - 1])
                throw new InvalidDataException("Selected fan arrow does not mark the final air cell");
            Debug.Log($"FAN paid step={step} power={fan.Power} input={node.Actuals.PowerInput} reach={reach}");
            checkpoint("ready");
            selection.Unselect();
            camera.RestoreState(new CameraState(new Vector3(70.5f, 17, 56.5f), -5.5f, 4, 30));
            coast = 1;
            FrameWatch.SetInterface(ui, false);
            return;
        }
        if (wheelPost.NumberOfAssignedWorkers != crew.Length || wheelPost.AssignedWorkers.Except(crew).Any())
            throw new InvalidDataException("Wheel crew changed during the crossing");
        if (dam)
        {
            if (fan.Power != FanDraft.FullPower || !carriers.Any(Approaching)) return;
            checkpoint("ready");
            quit();
            return;
        }
        if (mode == "reload-fire")
        {
            // The checkpoint already contains the fire and the sensor connection.
            if (clock.CompletedSteps == 0) return;
            sample = PulseSample + clock.CompletedSteps;
        }
        else if (step < 4) return;
        if (parked && parked.Power != 0) throw new InvalidDataException("Wrong fan powered");
        if (sensor) RecordCircuit(node);
        else if (stopped != (fan.Power == 0)) throw new InvalidDataException("Unexpected fan power");
        // A rising canal can shorten the line after the first reading.
        TraceOutlet(checkOutline: sample == 0);
        if (sample == 0) previous = rotor.localRotation;
        RecordStreet();
        if (mode == "pulse-fire" && sample == PulseSample)
        {
            checkpoint("pulse");
            speed.ChangeSpeed(1);
        }
        if (++sample < 31) return;
        checkpoint("after");
        quit();
    }

    private void TraceOutlet(bool checkOutline = true)
    {
        var range = fan.GetComponent<FanRange>();
        reach = range.Trace(air);
        int x = NearFan ? 69 : 70;
        // The short line ends above the discharge, just before the tank.
        if (NearFan ? reach != 3 : reach < 4)
            throw new InvalidDataException($"Fan at {x} stops after {reach} tiles");
        for (int i = 0; i < reach; i++)
            if (air[i] != new Vector3Int(x, 57 + i, 17)) throw new InvalidDataException("Fan faces away from road");
        if (!checkOutline) return;
        // Both positions cross the same street. Only the original crosses the bend.
        if (NearFan) district.CheckAirTiles(range);
        var coverage = range.GetBlocksInRange().ToArray();
        Debug.Log("FAN coverage " + string.Join(",", coverage));
        if (coverage.Any(p => p.x != x || p.z != 16 || p.y < 57 || p.y >= 57 + reach))
            throw new InvalidDataException("Fan outline extends outside the air stream");
        int pathLength = NearFan ? 1 : 4;
        foreach (int y in Enumerable.Range(NearFan ? 58 : 57, pathLength))
            if (!coverage.Contains(new Vector3Int(x, y, 16))) throw new InvalidDataException("Missing fan coverage on path");
    }

    // The day 216 gust carries a new parcel one or two tiles east before
    // a fan can see it. Feed the street from upwind of the crossing.
    private Vector3Int UpwindSource => air[1] + new Vector3Int(-2, 0, 0);

    private void Emit(FireFieldObservation data, Vector3Int source, byte amount, byte contamination)
    {
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        int index = grid.ToIndex(source.x, source.y, source.z);
        var existing = WildfireTransportFieldState.Unpack(data.TransportFields[index]);
        int level = existing.Smoke + amount;
        if (PackedCell.Terrain(data.Cells[index]) != 0 || level > LocalReadings.MaximumSmoke ||
            existing.Smoke != 0 && (existing.SmokeContamination != contamination || !Wide))
            throw new InvalidDataException($"Cannot add {amount} at {source} with {existing.Smoke} smoke");
        runtime.RegisterChange(new FireSimChange(index, SetSmoke: (byte)level, SetSmokeContamination: contamination));
    }

    private bool NearFan => mode.EndsWith("-near", StringComparison.Ordinal);
    private bool WarehouseFire => NearFan || mode.EndsWith("-fire", StringComparison.Ordinal);
    private bool Wide => mode.EndsWith("-wide", StringComparison.Ordinal);

    // Leave a clear interval so the circuit has to restart. In this
    // wind a longer uninterrupted series can saturate the upwind cell.
    private bool PulseDue()
    {
        if (sensor) return sample % 16 is 0 or 2 or 4 or 6;
        return Wide ? sample < 22 && sample % 2 == 0 : sample < 30 && sample % 5 == 0;
    }

    private void RecordStreet()
    {
        var data = IncidentWatch.ReadField(field);
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        var hazards = new WalkHazards(grid, data.Cells, data.TransportFields);
        int hot = 0, smoky = 0;
        int Risk(int x, int y)
        {
            var feet = new WalkPoint(x, y, 16);
            var cause = hazards.Inspect(feet)?.Hazard;
            if (cause is RouteHazard.Heat or RouteHazard.Flames)
            {
                if (!WarehouseFire) throw new InvalidDataException("Cannot isolate smoke on a burning road");
                hot++;
            }
            if (cause is RouteHazard.Smoke or RouteHazard.TaintedSmoke) smoky++;
            return hazards.Risk(feet);
        }
        for (int i = 0; i < road.Length; i++) road[i] = Risk(69 + i, 58);
        // The existing path bends north here. Both tiles are beyond the crossing.
        int bend = Risk(70, 59), approach = Risk(70, 60);
        int near = 0, downstream = 0;
        uint levels = 0;
        for (int i = 0; i < reach; ++i)
        {
            var p = air[i];
            int index = grid.ToIndex(p.x, p.y, p.z);
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[index]);
            if (gas.Smoke > 0 && gas.SmokeContamination != grade) throw new InvalidDataException("Mixed grade");
            levels |= (uint)gas.Smoke << (3 * i);
            if (i < 2) near += gas.Smoke;
            else downstream += gas.Smoke;
        }
        if (mode is "pulse-fire" or "reload-fire")
            Debug.Log($"LINE tick={clock.LastTick} levels={levels}");
        var source = WarehouseFire ? new Vector3Int(68, 58, 16) : UpwindSource;
        int radius = Wide ? 1 : 0;
        int emitted = !WarehouseFire && PulseDue() ? 5 : 0;
        if (WarehouseFire)
        {
            int index = grid.ToIndex(source.x, source.y, source.z);
            ushort cell = data.Cells[index];
            if (sample == 0)
                runtime.RegisterChange(new FireSimChange(index, SetWater: 0, SetHeat: 15, SetBurningLevel: 7));
            Debug.Log($"FAN fire={sample} fuel={PackedCell.Fuel(cell)} burning={PackedCell.BurningLevel(cell)} hot={hot} smoky={smoky} water={PackedCell.Water(cell)} heat={PackedCell.Heat(cell)} gas={WildfireTransportFieldState.Unpack(data.TransportFields[index]).Smoke}");
        }
        if (emitted > 0)
            for (int offset = -radius; offset <= radius; offset++)
                Emit(data, source + Vector3Int.up * offset, (byte)emitted, grade);
        int angle = Mathf.RoundToInt(Quaternion.Angle(previous, rotor.localRotation));
        previous = rotor.localRotation;
        Debug.Log($"FAN sample={sample} tick={clock.LastTick} revision={revision} power={fan.Power} angle={angle} reach={reach} " +
            $"grade={grade} source={source.x},{source.y},{source.z} radius={radius} emitted={emitted} near={near} downstream={downstream} outlet={bend},{approach} road={string.Join(",", road)}");
    }
}
#endif
