using System;
using System.IO;
using System.Reflection;
using Timberborn.DropdownSystem;
using System.Linq;
using Bindito.Core;
using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.TemplateSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.ToolSystem;
using UnityEngine;
using Wildfire.Timberborn.Automation;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

[Context("Game")]
public sealed class SensorConfiguration : Configurator
{
    protected override void Configure() => Bind<SensorObserver>().AsSingleton();
}

public sealed class SensorObserver(GameLoader loader, SpeedManager speed, FireSafetyField field, Ticker ticker,
    ConstructionFactory construction, TemplateNameMapper templates, BlockValidator validator,
    EntitySelectionService selection, CameraService camera, ToolGroupService groups, SensorFragment fragment) : IUpdatableSingleton
{
    private static string FileAt(string file) => Path.Combine(GroveDrill.Directory, file);
    private readonly string faction = File.ReadAllText(FileAt("faction"));
    private int frame;
    private HeatSensor first, second;
    private AirQualitySensor smoke, air;
    private long start;
    private bool done;

    public void UpdateSingleton()
    {
        if (done || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (++frame <= 20) speed.ChangeSpeed(0);
            if (frame == 20)
            {
                ticker.FinishFullTick();
                if (!field.Ready) throw new InvalidDataException("No fire observation");
                Build("DepthSensor", 23);
                first = Build("Wildfire.HeatSensor", 24).GetComponent<HeatSensor>();
                second = Build("Wildfire.HeatSensor", 25).GetComponent<HeatSensor>();
                smoke = Build("Wildfire.AirQualitySensor", 26).GetComponent<AirQualitySensor>();
                air = Build("Wildfire.AirQualitySensor", 27).GetComponent<AirQualitySensor>();
                CheckRange(second, "Wildfire.HeatSensor");
                CheckRange(air, "Wildfire.AirQualitySensor");
                camera.RestoreState(new CameraState(new Vector3(25.5f, 4.6f, 7.6f), -4.4f, 0, 31));
                start = field.Revision;
                speed.ChangeSpeed(1);
            }
            if (frame == 21 && field.Revision == start)
            {
                if (Time.frameCount - begun > 1800) throw new TimeoutException();
                frame--;
                return;
            }
            if (frame == 21)
            {
                speed.ChangeSpeed(0);
                ticker.FinishFullTick();
                Expect(first, false);
                Expect(second, false);
            }
            if (frame == 27) groups.EnterToolGroup(groups.GetGroup("BlockObjectToolGroupSpec.Automation"));
            if (frame == 45) Capture("tools");
            if (frame == 50) groups.ExitToolGroup();
            if (frame == 60) Capture("stand");
            if (frame == 65)
            {
                if (faction == "IronTeeth") first.Configure(NumericComparisonMode.Greater, 0);
                else first.Configure(NumericComparisonMode.Equal, 0);
                second.DuplicateFrom(first);
                Expect(second, true);
                // Show an active and an inactive lamp of each kind in the same view.
                smoke.Configure(NumericComparisonMode.Equal, 0);
                if (smoke.GetComponent<Automator>().State != AutomatorState.On ||
                    air.GetComponent<Automator>().State != AutomatorState.Off)
                    throw new InvalidDataException("Expected one air sensor to signal clean air");
                first.Configure(NumericComparisonMode.Greater, 4);
                Expect(first, false);
                Expect(second, true);
            }
            if (frame == 105) Capture("signal");
            if (frame == 115) selection.Select(second);
            if (frame == 145)
            {
                CheckSelected(second, first, "Wildfire.HeatSensor");
                Capture("panel");
            }
            if (frame == 155) selection.Select(air);
            if (frame == 181)
            {
                CheckSelected(air, smoke, "Wildfire.AirQualitySensor");
                Capture("smoke");
            }
            if (frame == 185)
            {
                const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
                var picker = (Dropdown)typeof(SensorFragment).GetField("_metric", hidden).GetValue(fragment);
                if (!picker.IsSet || picker.name != "AirMetric" || picker.panel == null || air.Metric != AirMetric.Smoke)
                    throw new InvalidDataException("Missing live air selector");
                typeof(Dropdown).GetMethod("SelectNext", hidden).Invoke(picker, new object[] { null });
                if (air.Metric != AirMetric.Contamination || air.Readings is null || smoke.Readings is null)
                    throw new InvalidDataException("Air signal selector did not switch");
                if (air.Mode != NumericComparisonMode.GreaterOrEqual || air.Threshold != 3 ||
                    air.Measurement != 0 || air.GetComponent<Automator>().State != AutomatorState.Off)
                    throw new InvalidDataException("Metric change altered comparison or missed clean air");
            }
            if (frame == 199) Capture("contamination");
            if (frame == 200)
            {
                var local = smoke.Readings;
                air.Configure(NumericComparisonMode.Greater, 0);
                smoke.DuplicateFrom(air);
                if (smoke.Metric != AirMetric.Contamination || smoke.Mode != NumericComparisonMode.Greater ||
                    smoke.Threshold != 0 || local != smoke.Readings)
                    throw new InvalidDataException("Copying the circuit changed its measurements");
                smoke.SelectMetric(AirMetric.Smoke);
                Debug.Log($"SENSOR density={smoke.Readings} contamination={air.Readings}");
            }
            if (frame == 207) Capture("comparison");
            if (frame == 210) selection.Select(smoke);
            if (frame == 229)
            {
                CheckSelected(smoke, air, "Wildfire.AirQualitySensor");
                Capture("other");
            }
            if (frame < 235) return;
            Debug.Log("SENSOR finished " + faction);
        }
        catch (Exception error) { Debug.LogError("SENSOR failed " + error); }
        done = true;
        Application.Quit();
    }

    private readonly int begun = Time.frameCount;
    private static void Capture(string name) => ScreenCapture.CaptureScreenshot(FileAt(name + ".png"));

    private static void CheckRange(FieldSensor sensor, string name)
    {
        var range = sensor.GetComponent<SensorRange>();
        var center = sensor.GetComponent<BlockObject>().Coordinates;
        var tiles = range.GetBlocksInRange().ToArray();
        Debug.Log($"SENSOR range {range.RangeName} center={center} tiles={tiles.Length}");
        // Each fixture has a flat terrace at level four, with a second sensor one tile away.
        if (range.RangeName != name || tiles.Length != 25 || tiles.Distinct().Count() != tiles.Length ||
            tiles.Any(t => Math.Abs(t.x - center.x) > 2 || Math.Abs(t.y - center.y) > 2 || t.z != center.z))
            throw new InvalidDataException("Incorrect sensor coverage");
    }

    private static void CheckSelected(FieldSensor current, FieldSensor neighbor, string name)
    {
        CheckRange(current, name);
        if (neighbor.GetComponent<SensorRange>().GetBlocksInRange().Any())
            throw new InvalidDataException("A neighboring instrument extended this sensor's range");
    }

    private void Expect(HeatSensor sensor, bool active)
    {
        var output = sensor.GetComponent<Automator>().State;
        Debug.Log($"SENSOR {sensor.Measurement} {sensor.Mode} {sensor.Threshold} = {output}");
        // The first paused automation update can sample the newly settled field.
        int expected = faction == "IronTeeth" && sensor == second ? (frame == 21 ? 2 : 1) : 0;
        if (sensor.Measurement != expected || output != (active ? AutomatorState.On : AutomatorState.Off))
            throw new InvalidDataException("Unexpected sensor reading");
    }

    private BlockObject Build(string name, int x)
    {
        var blueprint = templates.GetTemplate(name + "." + faction).Blueprint;
        var site = new Placement(new Vector3Int(x, 7, 4));
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), site))
            throw new InvalidDataException($"Cannot place {name}");
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site);
    }
}
