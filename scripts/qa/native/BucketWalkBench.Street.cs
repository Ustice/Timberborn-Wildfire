using System.IO;
using Timberborn.BehaviorSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    // Apply the recorded air to a level, single-file path. Supply a paid
    // bucket at the first junction and a fixed throwing stop at the other.
    internal static void Crossings(string directory)
    {
        var navigation = new TerrainRoutes(new(9, 9, 5)).Connect(Enumerable.Range(0, 8)
            .Select(i => new Vector3(4.5f, 1, i + .5f)).ToArray());
        var street = new Lane(navigation, 8, new Vector3(4.5f, 1, 7.5f));
        using var table = new StreamWriter(Path.Combine(directory, "walk.csv"));
        table.WriteLine("seed,scenario,method,entry,launch,outcome,exposed");
        foreach (var line in File.ReadLines(Path.Combine(directory, "street.csv")))
        {
            var row = line.Split(',');
            var data = row.Skip(3).Select(uint.Parse).ToArray();
            Require(data.Length == 12 * 8 * 2, "Wrong street recording length");
            foreach (bool reverse in new[] { false, true })
            for (int launch = 0; launch < 15; launch++)
            {
                using var worker = new BucketWalkBench(lane: street);
                var outcome = worker.Cross(data, reverse, launch, out bool exposed);
                string entry = reverse ? "far" : "near";
                table.WriteLine($"{row[0]},{row[1]},{row[2]},{entry},{launch},{outcome},{(exposed ? 1 : 0)}");
            }
        }
    }

    // One smoke pulse every three field steps. Five native ticks cover one
    // pulse interval. Leave a fourth interval to finish the last departure.
    private string Cross(uint[] data, bool reverse, int launch, out bool exposed)
    {
        exposed = false;
        int last = -1;
        for (int tick = launch; tick < 20; tick++)
        {
            int age = tick * 3 / 5;
            if (age != last)
            {
                for (int j = 0; j < 8; j++)
                for (int layer = 0; layer < 2; layer++)
                    board.Air[ResponseBoard.Grid.ToIndex(4, j, 1 + layer)] =
                        data[age * 16 + (reverse ? 7 - j : j) * 2 + layer];
                Set(resources, "<FieldRevision>k__BackingField", (long)age + 1);
                Require(field.Revision == age + 1, "Stale volunteer field");
                last = age;
            }
            if (tick == launch && !field.SafeRoute(actor.ResponseOrigin, approach)) return "closed";
            bool safe = field.SafePosition(host.transform.position);
            exposed |= !safe;
            speed.Tick();
            rig.Walker.Tick();
            var status = actor.Tick(24f / 768);
            rig.Mover.Tick();
            Require(!safe || field.SafePosition(host.transform.position), "Volunteer walked into a closed tile");
            if (actor.Phase == BorrowedDutyPhase.AwaitingApplication)
            {
                if ((tick + 1) * 3 / 5 == age) continue;
                Require(actor.TryPrepareWaterApplication(out var application, out var commit) &&
                    application.CellIndex == fire && application.AddWater == 3, "Invalid crossing throw");
                commit();
                Require(bucket.IsEmpty && !actor.ReturnAssigned, "Throw left a second bucket");
                return "threw";
            }
            if (status == ExecutorStatus.Running && actor.Phase == BorrowedDutyPhase.ApproachingFire) continue;
            Require(actor.RetainedWater && actor.WaterStock == 1, "Lost the interrupted delivery");
            return "held";
        }
        throw new InvalidDataException("Street recording ended before the worker finished");
    }
}
