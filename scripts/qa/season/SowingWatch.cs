using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Planting;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// Four empty plots beside active farmhouses. Let the game choose planting
// order and workers. The first plot is the untreated control.
internal sealed class SowingWatch
{
    private static readonly Vector3Int[] Beds =
        { new(68, 67, 16), new(69, 67, 16), new(69, 68, 16), new(69, 72, 16) };
    private readonly IBlockService blocks;
    private readonly TimberbornFertilizeDesignationService orders;
    private readonly FertilizerSatchel[] satchels;
    private readonly string[] previous = new string[Beds.Length];
    private readonly bool repaint;
    private readonly SowingReceipts receipts;
    private bool saved, checkedCancellation;
    private long seen = -1;
    private int frames;

    internal SowingWatch(EntityRegistry entities, IBlockService blocks,
        TimberbornFertilizeDesignationService orders, string mode)
    {
        this.blocks = blocks;
        this.orders = orders;
        bool resume = mode != "sowing";
        saved = resume;
        if (Beds.Any(Planted) || orders.FertilizeDesignationCount != (resume ? 7 : 4))
            throw new InvalidDataException("Unexpected opening farm");
        if (!resume)
            foreach (var bed in Beds.Skip(1)) orders.AddFertilizeDesignation(Index(bed));
        satchels = entities.Entities.Select(e => e.GetComponent<FertilizerSatchel>())
            .Where(s => s && s.GetComponent<Planter>()).ToArray();
        repaint = mode == "sowing-repaint";
        if (mode == "sowing-cancelled") receipts = new SowingReceipts(satchels, blocks);
    }

    private static int Index(Vector3Int p) => p.x + 128 * (p.y + 128 * p.z);
    private bool Planted(Vector3Int p) => blocks.GetBottomObjectComponentAt<Plantable>(p);

    internal void Observe(FireSafetyField field, Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (++frames == 22)
        {
            if (repaint)
            {
                int cell = Index(Beds[3]); // First carrier's destination in the pinned save.
                orders.RemoveFertilizeDesignation(cell);
                orders.AddFertilizeDesignation(cell);
            }
            checkpoint("marked");
            speed.ChangeSpeed(3);
        }
        // This colony has no warehouse accepting ash. Check the original
        // farmer before there are growing plants to take the spare dose.
        if ((repaint || receipts != null) && !checkedCancellation && field.Revision >= 3)
        {
            checkedCancellation = true;
            checkpoint("cancelled");
            speed.ChangeSpeed(3);
        }
        if (seen == field.Revision) return;
        seen = field.Revision;
        var snapshot = IncidentWatch.ReadField(field);
        for (int i = 0; i < Beds.Length; i++)
        {
            var bed = Beds[i];
            int cell = Index(bed);
            if (orders.HasFertilizeDesignation(cell) != (i != 0))
                throw new InvalidDataException("Lost field mark or marked control");
            uint dose = (snapshot.TransportFields[cell] >> 9) & 63;
            string state = $"planted={Planted(bed)} dose={dose}";
            if (previous[i] == state) continue;
            previous[i] = state;
            Debug.Log($"SOW t={seen} cell={cell} {state}");
        }

        if (!saved && satchels.Any(s => s.Loaded))
        {
            saved = true;
            checkpoint("sowing");
            speed.ChangeSpeed(3);
        }
        if (seen < 60) return;
        receipts?.Finish();
        checkpoint("end");
        quit();
    }
}
