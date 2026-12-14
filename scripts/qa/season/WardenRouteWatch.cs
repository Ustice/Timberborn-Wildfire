using System;
using Timberborn.BehaviorSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Private observer. Follow the physical position even after the worker loses
// the job. Native navigation can report a different access point indoors.
public sealed class WardenRouteWatch(FireSafetyField field) : ITickableSingleton, ILateTickable
{
    private Worker subject;
    private BehaviorManager behavior;
    private int elapsed;
    private long offset;
    private WalkPoint last;
    private WalkHazards previous;

    public void Follow(Worker worker, long step)
    {
        subject = worker;
        behavior = worker.GetComponent<BehaviorManager>();
        offset = step - field.Revision;
        Observe();
    }

    public void Tick()
    {
        if (!subject || elapsed >= 96) return;
        elapsed++;
        try { Observe(); }
        catch (Exception e)
        {
            Debug.LogError("SEASON failed tracing Warden route " + e);
            elapsed = 96;
        }
        if (elapsed == 96) previous = default;
    }

    private void Observe()
    {
        var data = IncidentWatch.ReadField(field);
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        var hazards = new WalkHazards(grid, data.Cells, data.TransportFields);
        var p = subject.Transform.position;
        var point = new WalkPoint(p.x, p.z, p.y);
        int risk = hazards.Risk(point);
        if (risk < 0) throw new InvalidOperationException("Invalid Warden location or field");
        bool before = elapsed == 0 || Clear(previous, last, point);
        bool after = elapsed == 0 || Clear(hazards, last, point);
        int index = grid.ToIndex((int)p.x, (int)p.z, (int)p.y);
        int above = (int)p.y + 1 < data.Depth ? index + data.Width * data.Height : index;
        int flame = Math.Max(PackedCell.BurningLevel(data.Cells[index]), PackedCell.BurningLevel(data.Cells[above]));
        Debug.Log(FormattableString.Invariant($"WARDEN_ROUTE elapsed={elapsed} step={offset+field.Revision} x={p.x:R} y={p.z:R} z={p.y:R} risk={risk} flame={flame} before={before} after={after} job={behavior.RunningExecutor.Name}"));
        previous = hazards;
        last = point;
    }

    private static bool Clear(WalkHazards hazards, WalkPoint start, WalkPoint end)
    {
        var walk = new FireWalk(hazards, start, escaping: false);
        return walk.Advance(end) && walk.CanStop;
    }
}
