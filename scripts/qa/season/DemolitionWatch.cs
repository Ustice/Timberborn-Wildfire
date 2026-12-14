using System;
using System.IO;
using System.Linq;
using Timberborn.AutomationBuildings;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Explosions;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Automation;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// The observer uses normal native placement, triggering and sampling. It never edits the fire field.
public sealed class DemolitionWatch(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, CameraService camera, FireSafetyField field, SpeedManager speed)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("demolition"));
    private float deadline;
    private long previous;
    private int next;
    private Dynamite first;
    private bool resume;
#if WILDFIRE_INCIDENT_FILM
    private int frame;
#endif

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (next == 0)
        {
            resume = File.ReadAllText(FileAt("demolition")) == "resume";
            camera.RestoreState(new CameraState(new Vector3(47, 11f, 37.7f), -5f, 11, 48));
            if (!resume)
            {
                var sensor = Build("Wildfire.AirQualitySensor", 47, 38).GetComponent<AirQualitySensor>();
                sensor.Configure(NumericComparisonMode.Greater, 0);
                first = Build("Dynamite", 47, 37).GetComponent<Dynamite>();
                Build("Dynamite", 46, 37);
            }
            previous = field.Revision;
            deadline = Time.realtimeSinceStartup + 60;
            next++;
            speed.ChangeSpeed(1);
            return;
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Demolition did not finish");
#if WILDFIRE_INCIDENT_FILM
        if (!resume && next <= 8 && ++frame % 2 == 0)
            FrameWatch.Screenshot(FileAt($"demolition-{frame/2:D4}.png"));
#endif
        if (field.Revision == previous) return;
        previous = field.Revision;
        checkpoint($"sample-{next}");
        if (next == 1 && !resume) first.Trigger();
        if (next == 10) { Debug.Log("DEMOLITION complete"); quit(); return; }
        speed.ChangeSpeed(1);
        next++;
    }

    private BlockObject Build(string name, int x, int y)
    {
        var blueprint = templates.GetTemplate(name + ".Folktails").Blueprint;
        var site = new Placement(new Vector3Int(x, y, 11));
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), site))
            throw new InvalidDataException($"Invalid site for {name}");
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site).GetComponent<BlockObject>();
    }
}
