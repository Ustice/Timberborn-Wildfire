using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using Timberborn.WaterBuildings;
using Timberborn.WaterSystem;
using UnityEngine;

namespace Wildfire.Research;

// A dry 1x1 reservoir immediately east of a vanilla floodgate. All water
// enters before the order is confirmed. No direct water changes during play.
public sealed class GroveFloodgate(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, IThreadSafeWaterMap water, IWaterService liquid, EntityRegistry entities)
{
    private readonly string choice = File.Exists(PathAt("gate")) ? File.ReadAllText(PathAt("gate")) : "";
    private static string PathAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private static readonly Vector3Int Tree = new(23, 10, 4);
    private static readonly Vector3Int Outlet = Tree + Vector3Int.right;
    private static readonly Vector3Int Pond = Outlet + Vector3Int.right;
    private Floodgate gate;
    public bool Active => choice.Length != 0;

    public void Prepare(bool resumed)
    {
        if (resumed)
            gate = entities.Entities.Select(e => e.GetComponent<Floodgate>()).Single(g => g &&
                g.GetComponent<BlockObject>().Coordinates == Outlet);
        else
        {
            if (!water.TryGetColumnFloor(Pond, out int floor) || floor != Pond.z || water.CellIsUnderwater(Pond))
                throw new InvalidDataException("Expected a dry, level pond site.");
            foreach (var side in new[] {Vector3Int.up, Vector3Int.down, Vector3Int.right})
                Build("Levee", Pond + side);
            gate = Build("Floodgate", Outlet).GetComponent<Floodgate>();
            gate.SetHeightAndSynchronize(1f);
            liquid.AddCleanWater(Pond, .9f);
        }
        Debug.Log($"BURN gate setup={choice} resumed={resumed} height={gate.Height}");
    }

    private BlockObject Build(string name, Vector3Int position)
    {
        var blueprint = templates.GetTemplate(name + ".Folktails").Blueprint;
        var placement = new Placement(position);
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidDataException($"Cannot place {name} at {position}");
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
    }

    public void Observe(long step)
    {
        if (step == (choice == "late" ? 25 : 5) && choice != "closed")
            gate.SetHeightAndSynchronize(choice == "half" ? .5f : 0f);
        if (step == 6 && choice == "pulse") gate.SetHeightAndSynchronize(1f);
        Debug.Log(FormattableString.Invariant($"BURN gate={step} height={gate.Height:R} pond={water.WaterDepth(Pond):R} outlet={water.WaterDepth(Outlet):R} tree={water.WaterDepth(Tree):R} wet={water.CellIsUnderwater(Tree)}"));
    }
}
