#if MIST_TRIAL || FAN_TRIAL
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Coordinates;
using Timberborn.BuildingRange;
using UnityEngine;
#if FAN_TRIAL
using Wildfire.Timberborn.Fan;
#endif

namespace Wildfire.Research;

internal static class AirPreview
{
    private static readonly (Orientation, Vector3Int)[] Facings =
    {
        (Orientation.Cw0, Vector3Int.up), (Orientation.Cw90, Vector3Int.right),
        (Orientation.Cw180, Vector3Int.down), (Orientation.Cw270, Vector3Int.left)
    };

#if MIST_TRIAL
    internal static void Tower(Preview preview, IPreviewValidator range, BlockObjectSpec block, Vector3Int site)
    {
        // Anchor each rotation at the blueprint entrance. The tower itself
        // derives the spray from worker access, so these can disagree.
        var door = site + Vector3Int.up * 2;
        foreach (var (orientation, forward) in Facings)
        {
            var basis = new Placement(Vector3Int.zero, orientation, default);
            var offset = PositionedEntrance.From(block.GetBlocks(), block.Entrance, basis).Coordinates;
            preview.Reposition(new Placement(door - offset, orientation, default));
            var cells = preview.GetComponent<IBuildingWithRange>().GetBlocksInRange().ToArray();
            var across = new Vector3Int(-forward.y, forward.x, 0);
            var expected = Enumerable.Range(-3, 6).Select(i => door + across * i);
            if (!range.IsValid(out _) || !cells.SequenceEqual(expected))
                throw new InvalidDataException($"Wrong {orientation} mist strip {string.Join(",", cells)}");
            Debug.Log($"MIST preview {orientation} strip={string.Join(",", cells)}");
        }
    }
#endif

#if FAN_TRIAL
    internal static void Fan(Preview preview, IPreviewValidator range, BlockObjectSpec _, Vector3Int site)
    {
        var marker = preview.GetComponent<FanOutletMarker>();
        var line = new Vector3Int[Wildfire.Core.FanDraft.Reach];
        marker.OnPreviewSelect();
        foreach (var (orientation, forward) in Facings)
        {
            // Turn without waiting for the quarter-second water refresh.
            preview.Reposition(new Placement(site, orientation, default));
            int length = preview.GetComponent<FanRange>().Trace(line);
            marker.Update();
            Vector3Int? end = length > 0 ? site + Vector3Int.forward + length * forward : null;
            bool valid = range.IsValid(out var warning);
            int expected = orientation switch { Orientation.Cw0 => 5, Orientation.Cw90 => 0, Orientation.Cw180 => 3, _ => 4 };
            if (length != expected || marker.Outlet != end || valid != end.HasValue)
                throw new InvalidDataException($"Wrong {orientation} fan outlet {marker.Outlet} expected {end} {warning}");
            Debug.Log($"FAN preview {orientation} reach={length} arrow={end}");
        }
        marker.OnPreviewUnselect();
        if (marker.Outlet.HasValue) throw new InvalidDataException("Preview arrow still present");
    }
#endif
}
#endif
