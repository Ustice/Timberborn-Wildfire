using System.IO;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Common;
using Timberborn.BehaviorSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    // Timberborn's Pine occupies three cells, even when only its base is on fire.
    private static void PlaceTree(IBlockService blocks, Vector3Int trunk)
    {
        var tree = Empty<BlockObject>();
        for (int i = 0; i < 3; i++) Occupy(blocks, trunk + Vector3Int.forward * i, tree);
    }

    private static void Occupy(IBlockService blocks, Vector3Int cell, BlockObject owner)
    {
        var storage = blocks.GetType().GetField("_blocks", BindingFlags.NonPublic | BindingFlags.Instance);
        var map = (Array3D<WorldBlock>)storage.GetValue(blocks);
        map.GetRefAt(cell).SetBlockObject(owner, Block.FullFrom(cell));
    }

    // Supply a narrow deck three levels above a fire (west) and pond (east).
    // No ground route or tank. Timberborn connects and searches the supplied floors.
    private static void Catwalk(string phase, string directory, bool coverFire)
    {
        var file = Path.Combine(directory, "catwalk.json");
        var saved = phase == "load" ? ReadWorld(file) : null;
        using var pond = new WaterBench(saved == null ? .5f : .3f, 0);
        var map = pond.World;
        var deck = new Vector3(6.5f, 4, 6.5f);
        var path = Enumerable.Range(0, 7).Select(y => new Vector3(6.5f, 4, y + .5f));
        var entries = Enumerable.Range(1, 7).Select(x => new Vector3(x + .5f, 4, .5f));
        var nav = new TerrainRoutes(map.Size.TotalSize).Connect(path.Concat(entries));
        var trunk = new Vector3Int(5, 6, 1);
        PlaceTree(map.Blocks, trunk);
        var lane = new Lane(nav, path.First(), trunk);
        using var worker = new BucketWalkBench(saved, lane, pond: pond);
        var runner = worker.actor;
        if (saved == null)
        {
            var crews = worker.bell.Mobilization;
            Require(crews.SurveyBank(worker.bell)?.Pickup == deck, "Bell missed the catwalk");
            int lid = map.Indices.CellToIndex(new(7, 6)) + 2 * map.Indices.VerticalStride;
            map.Solids[lid] = true;
            Require(crews.SurveyBank(worker.bell)?.Pickup == null, "Covered pond still offered a pickup");
            map.Solids[lid] = false;
            worker.ReachSupply();
            pond.CompleteDemand();
            pond.CompleteDemand();
            if (!coverFire) worker.Save(file);
        }
        Require(runner.WaterStock == 1 && Mathf.Approximately(pond.RemainingWater, .3f) &&
            worker.field.AtSafeEndpoint(worker.host.transform.position, deck), "Missing catwalk pickup");
        Require(new WardenTargetSelector(worker.field).TryFindTarget(deck, deck, out var aim) &&
            aim.CellIndex == worker.fire, "Tree's own crown stopped a Warden from aiming at its base");
        int legs = worker.legs;
        var pickup = worker.host.transform.position;
        worker.Step();
        Require(runner.Phase == BorrowedDutyPhase.AwaitingApplication && worker.legs == legs &&
            worker.host.transform.position == pickup, "Worker left the catwalk pickup to throw");
        if (coverFire)
        {
            // A separate structure immediately above the crown must still block both crews.
            Occupy(map.Blocks, new(5, 6, 4), Empty<BlockObject>());
            Require(!new WardenTargetSelector(worker.field).TryFindTarget(pickup, deck, out _),
                "Warden targeted a tree through a roof");
            Require(!runner.TryPrepareWaterApplication(out _, out _) && runner.Tick(.01f) == ExecutorStatus.Success &&
                runner.RetainedWater && runner.WaterStock == 1, "A new roof did not protect the target or preserve the water");
        }
        else
        {
            Require(runner.TryPrepareWaterApplication(out var input, out var commit) &&
                input.CellIndex == worker.fire && input.AddWater == 3, "Catwalk pour missed the fire");
            commit();
            Require(worker.bucket.IsEmpty && !runner.TryPrepareWaterApplication(out _, out _), "Duplicate catwalk pour");
        }
        Debug.Log($"BENCH catwalk {phase} deck={pickup} remaining={pond.RemainingWater:R} extra walks={worker.legs - legs} roof={coverFire} bucket={runner.WaterStock}");
        if (coverFire)
        {
            Require(worker.TryResumeReturn(), "Could not resume the walk back from the catwalk");
            worker.FinishOverflow(null);
        }
        Require(Mathf.Approximately(pond.RemainingWater, .3f), "Charged for a second bucket");
    }
}
