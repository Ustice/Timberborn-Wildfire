using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.DropdownSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Wildfire.Timberborn.FireSafety;
using UnityEngine;
using Wildfire.Timberborn.Automation;

namespace Wildfire.Research;

public sealed class HeatSensorWatch(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, EntitySelectionService selection, CameraService camera,
    EntityRegistry entities, SensorFragment fragment, ILevelVisibilityService levels,
    FireSafetyField field, SpeedManager speed, HeatView heat)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("heat-sensor"));
    private int frame;
    private HeatSensor first, second;
    private bool fresh, resume;
    private float deadline;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (resume && frame >= 10)
        {
            if (Time.unscaledTime > deadline) throw new TimeoutException("Waiting for live heat");
            if (field.Revision < 18) return;
            speed.ChangeSpeed(0);
            checkpoint("advanced");
            Debug.Log("HILLSIDE complete");
            quit();
            return;
        }
        switch (++frame)
        {
            case 1:
                camera.RestoreState(new CameraState(new Vector3(46.8f, 11f, 37.7f), -3.2f, 11, 38));
                var mode = File.ReadAllText(FileAt("heat-sensor"));
                fresh = mode == "fresh";
                resume = mode == "resume";
                first = fresh ? Build(47) : Existing(47);
                second = fresh ? Build(48) : Existing(48);
                if (fresh)
                {
                    first.Configure(NumericComparisonMode.GreaterOrEqual, 10);
                    second.DuplicateFrom(first);
                }
                break;
            case 10:
                if (resume)
                {
                    // Check the native signal as restored before sampling again.
                    Check(first, true);
                    Check(second, false);
                    levels.SetMaxVisibleLevel(3);
                    checkpoint("restored");
                    deadline = Time.unscaledTime + 90;
                    speed.ChangeSpeed(1);
                    break;
                }
                Check(first, fresh);
                Check(second, fresh);
                selection.Select(first);
                checkpoint("sensors");
                break;
            case 41:
                Capture(fresh);
                break;
            case 46:
                ChangeScope();
                Check(first, !fresh);
                Check(second, fresh);
                checkpoint("mixed");
                break;
            case 74:
                Capture(!fresh);
                break;
            case 78:
                levels.SetMaxVisibleLevel(3);
                Check(first, !fresh);
                Check(second, fresh);
                break;
            case 88:
                levels.ResetMaxVisibleLevel();
                second.DuplicateFrom(first);
                Check(second, !fresh);
                checkpoint("copied");
                Member<UnityEngine.UIElements.Toggle>(heat, "_toggle").value = true;
                break;
            case 112:
                var legend = Member<UnityEngine.UIElements.VisualElement>(heat, "_legend");
                var selector = Member<Dropdown>(fragment, "_metric");
                Debug.Log($"HILLSIDE legend={legend.worldBound} selector={selector.worldBound}");
                ScreenCapture.CaptureScreenshot(FileAt("combined.png"));
                break;
            case 120:
                Debug.Log("HILLSIDE complete");
                quit();
                break;
        }
    }

    private static void Capture(bool exposed) =>
        ScreenCapture.CaptureScreenshot(FileAt(exposed ? "exposed.png" : "ground.png"));

    private HeatSensor Existing(int x) =>
        entities.Entities.Select(e => e.GetComponent<HeatSensor>())
            .Single(s => s && s.GetComponent<BlockObject>().Coordinates == new Vector3Int(x, 38, 11));

    private static T Member<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);

    private void ChangeScope()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var picker = Member<Dropdown>(fragment, "_metric");
        var comparison = Member<Dropdown>(fragment, "_mode");
        if (comparison == picker || !comparison.IsSet || !picker.IsSet || picker.name != "HeatScope" || picker.panel == null)
            throw new InvalidDataException("Missing heat selector");
        typeof(Dropdown).GetMethod(fresh ? "SelectNext" : "SelectPrevious", hidden).Invoke(picker, new object[] { null });
    }

    private static void Check(HeatSensor sensor, bool exposed)
    {
        var signal = sensor.GetComponent<Automator>().State;
        Debug.Log($"HILLSIDE {sensor.GetComponent<BlockObject>().Coordinates} scope={sensor.Scope} reading={sensor.Measurement} threshold={sensor.Threshold} signal={signal}");
        if (sensor.Mode != NumericComparisonMode.GreaterOrEqual || sensor.Scope != (exposed ? HeatScope.Exposed : HeatScope.IncludingGround) ||
            sensor.Measurement != (exposed ? 7 : 14) || sensor.Threshold != 10 ||
            signal != (exposed ? AutomatorState.Off : AutomatorState.On))
            throw new InvalidDataException("Unexpected hillside reading or signal");
    }

    private HeatSensor Build(int x)
    {
        var blueprint = templates.GetTemplate("Wildfire.HeatSensor.Folktails").Blueprint;
        var site = new Placement(new Vector3Int(x, 38, 11));
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), site))
            throw new InvalidDataException($"Cannot place heat sensor at {x}");
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site).GetComponent<HeatSensor>();
    }
}
