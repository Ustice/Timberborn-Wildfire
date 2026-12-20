using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Research;

public sealed partial class AshWatch
{
    private bool clearance, stacked;
    private int placementStage;
    private BlockObject preview;
    private BlockObject site;

    private void CheckClearance(Action<string> save, SpeedManager speed, Action quit, long revision)
    {
        var placement = new Placement(new Vector3Int(66, 51, 16));
        if (placementStage == 0)
        {
            output.GetComponent<PausableBuilding>().Pause();
            // Make one dry landing tile available in the planted grove.
            if (!stacked) ClearDeadOak(63);
            var spec = templates.GetTemplate("Platform.IronTeeth").Blueprint.Specs.OfType<BlockObjectSpec>().Single();
            if (!validator.BlocksValid(spec, placement)) throw new InvalidDataException("Cannot place the test platform");
            preview = factory.CreateAsPreview(spec, null, placement);
            if (!preview.IsPreview || preview.AddedToService) throw new InvalidDataException("Invalid preview");
            speed.ChangeSpeed(1);
            placementStage++;
        }
        if (placementStage == 1 && revision >= 2)
        {
            save("hover");
            UnityEngine.Object.Destroy(preview.GameObject);
            site = construction.CreateAsUnfinished(new EntitySetup.Builder(templates.GetTemplate("Platform.IronTeeth").Blueprint), placement);
            if (!site.IsUnfinished || !site.AddedToService) throw new InvalidDataException("Expected a construction site");
            save("placed");
            speed.ChangeSpeed(1);
            placementStage++;
        }
        if (placementStage == 2 && revision >= 4)
        {
            save("cleared");
            Debug.Log($"ASH_CLEAR unfinished={site.IsUnfinished}");
            quit();
            placementStage++;
        }
    }
}
