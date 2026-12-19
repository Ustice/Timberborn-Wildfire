using Timberborn.BlockSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Sample the two volunteers at the inventory callbacks. By the next duty
// observation one may already have started walking back to work.
internal sealed class BucketLiftWatch(ITerrainService terrain, IBlockService blocks,
    IThreadSafeWaterMap water, FireSafetyField field)
{
    private BorrowedDutyExecutor previousReceiver;

    internal void Record(BorrowedDutyExecutor sender, BorrowedDutyExecutor receiver)
    {
        var low = sender.Transform.position;
        var high = receiver.Transform.position;
        Debug.Log(System.FormattableString.Invariant($"BELL_LIFT revision={field.Revision} from={sender.EntityId:N} to={receiver.EntityId:N} lower={Position(low)} upper={Position(high)} clear={Clear(low, 3) && Clear(high, 2)}"));
        // Check for a third worker in reach without scanning the district.
        var peer = previousReceiver;
        previousReceiver = receiver;
        if (peer && peer != sender && peer != receiver && peer.NativeExecutionOwned)
            Debug.Log(System.FormattableString.Invariant($"LINE_PEER revision={field.Revision} actor={peer.EntityId:N} phase={peer.Phase} at={Position(peer.Transform.position)}"));
    }

    // Log in map order, with elevation last, matching the saved terrain.
    private static string Position(Vector3 p) => System.FormattableString.Invariant($"{p.x:R},{p.z:R},{p.y:R}");

    private bool Clear(Vector3 p, int height)
    {
        var cell = new Vector3Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z), Mathf.RoundToInt(p.y));
        if (cell.z < 1 || cell.z + height > terrain.Size.z ||
            cell.x < 0 || cell.y < 0 || cell.x >= terrain.Size.x || cell.y >= terrain.Size.y ||
            !terrain.OnGround(cell) || water.CellIsUnderwater(cell)) return false;
        for (int i = 0; i < height; i++, cell.z++)
            if (terrain.Underground(cell) || blocks.AnyObjectAt(cell)) return false;
        return field.SafePosition(p) && field.SafePosition(p + Vector3.up);
    }
}
