#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.CameraSystem;
using Timberborn.Goods;
using Timberborn.Coordinates;
using Timberborn.Buildings;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fan;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

public sealed partial class FanWatch
{
    private WardenStation post;
    private Worker warden;
    private bool Shortage => mode is "vent-across-water" or "vent-across-foam";
    private bool Across => mode.StartsWith("vent-across", StringComparison.Ordinal);

    private void StaffWheel(int x, int y)
    {
        var wheel = district.AddBlock("LargePowerWheel.IronTeeth", new Vector3Int(x, y, 16), Orientation.Cw180);
        wheel.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
    }

    private SmokeFan AcrossStreet()
    {
        district.ClearPlot("Forester.IronTeeth", 65, 58, 1, 1);
        district.ClearPlot("RuinColumnH2", 63, 58, 1, 1);
        district.ClearPlot("RuinColumnH1", 67, 58, 1, 1, 15);
        district.AddBlock("Platform.IronTeeth", new Vector3Int(67, 58, 15));
        district.ClearPlot("Kohlrabi", 68, 58, 3, 1);
        district.ClearPlot("Kohlrabi", 71, 57, 3, 3);
        district.ClearPlot("Kohlrabi", 72, 60, 1, 1);
        district.AddBlock("Path", new Vector3Int(72, 60, 16));
        StaffWheel(73, 59);
        for (int x = 66; x <= 70; ++x)
            district.AddBlock("PowerShaft.IronTeeth", new Vector3Int(x, 58, 16), Orientation.Cw90);
        return district.AddBlock("Wildfire.SmokeFan.IronTeeth", new Vector3Int(65, 58, 16), Orientation.Cw270)
            .GetComponent<SmokeFan>();
    }

    private SmokeFan AlongStreet()
    {
        district.ClearPlot("Oak", 60, 55, 5, 1);
        district.ClearPlot("Oak", 60, 56, 3, 1);
        district.ClearPlot("Oak", 64, 56, 1, 1);
        district.ClearPlot("RuinColumnH1", 61, 54, 1, 1, 15);
        district.AddBlock("Platform.IronTeeth", new Vector3Int(61, 54, 15));
        StaffWheel(62, 56);
        district.AddBlock("PowerShaft.IronTeeth", new Vector3Int(63, 55, 16), Orientation.Cw90);
        return district.AddBlock("Wildfire.SmokeFan.IronTeeth", new Vector3Int(64, 55, 16)).GetComponent<SmokeFan>();
    }

    private void ObserveVent(Action<string> checkpoint, Action quit)
    {
        bool building = mode is "vent-build" or "vent-across";
        if (!fan)
        {
            post = entities.Entities.Select(e => e.GetComponent<WardenStation>()).Single(s => s && s.Operational);
            warden = post.Workplace.AssignedWorkers.Single();
            fan = building ? (Across ? AcrossStreet() : AlongStreet())
                : entities.Entities.Select(e => e.GetComponent<SmokeFan>()).Single(f => f);
            if (mode.EndsWith("-stop", StringComparison.Ordinal)) fan.GetComponent<PausableBuilding>().Pause();
            if (Shortage)
            {
                var stock = post.Inventory;
                if (stock.AmountInStock("Water") != 5 || stock.AmountInStock(WardenStation.FoamId) != 0)
                    throw new InvalidDataException("Unexpected supplies at the station");
                stock.TakeExisting(new GoodAmount("Water", 4));
                if (mode == "vent-across-foam") stock.GiveExisting(new GoodAmount(WardenStation.FoamId, 1));
                selection.Select(post);
            }
            else selection.Select(fan);
            camera.RestoreState(new CameraState(new Vector3(64, 16, 60), 0, 10, 45));
            deadline = Time.realtimeSinceStartup + 100;
            speed.ChangeSpeed(building ? 3 : 1);
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Approach timed out");
        if (step == clock.CompletedSteps) return;
        step = clock.CompletedSteps;
        if (post.Workplace.AssignedWorkers.Single() != warden) throw new InvalidDataException("Warden changed");
        if (building)
        {
            int length = fan.GetComponent<FanRange>().Trace(air);
            if (step % 8 == 1) Debug.Log($"VENT step={step} power={fan.Power} reach={length}");
            if (step > 90) throw new InvalidDataException("Wheel failed to start");
            if (fan.Power != FanDraft.FullPower) return;
            if (++sample < 4) return;
            var outlet = Across ? new Vector3Int(63, 58, 17) : new Vector3Int(64, 62, 17);
            if (length != (Across ? 2 : 7) || air[length - 1] != outlet) throw new InvalidDataException("Bad outlet");
            Debug.Log($"VENT powered={step} reach={length}");
            checkpoint("ready");
            quit();
            return;
        }
        ObserveApproach(checkpoint, quit);
    }

    private void ObserveApproach(Action<string> checkpoint, Action quit)
    {
        var data = IncidentWatch.ReadField(field);
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        var hazards = new WalkHazards(grid, data.Cells, data.TransportFields);
        var pos = warden.Transform.position;
        int root = grid.ToIndex(65, 56, 16);
        if (step == 1)
        {
            route.Follow(warden, clock.LastTick);
            runtime.RegisterChange(new FireSimChange(root, Ignite: true));
        }
        if (Shortage)
        {
            int neighbor = grid.ToIndex(64, 56, 16);
            if (step == 7) runtime.RegisterChange(new FireSimChange(neighbor, Ignite: true));
            int foam = post.Inventory.AmountInStock(WardenStation.FoamId);
            Debug.Log($"SUPPLY tick={clock.LastTick} foam={foam} restocking={post.Restocking} first={data.Cells[root]} second={data.Cells[neighbor]}");
        }
        var line = new int[FanDraft.Reach];
        var grades = new int[line.Length];
        var risks = new int[line.Length];
        for (int i = 0; i < line.Length; i++)
        {
            int index = grid.ToIndex(64, 56 + i, 17);
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[index]);
            line[i] = gas.Smoke;
            grades[i] = gas.SmokeContamination;
            risks[i] = hazards.Risk(new WalkPoint(64.5, 56.5 + i, 16));
        }
        // Identical inputs even when one street clears faster. Do not
        // overwrite a different grade or silently saturate a column.
        if (step is 1 or 5 or 9 or 13)
        {
            if (line[2] > 3 || line[2] > 0 && grades[2] != 5)
                throw new InvalidDataException($"Cannot inject matched dose at step {step}");
            runtime.RegisterChange(new FireSimChange(grid.ToIndex(64, 58, 17),
                SetSmoke: (byte)(line[2] + 4), SetSmokeContamination: 5));
        }
        var verge = WildfireTransportFieldState.Unpack(data.TransportFields[grid.ToIndex(63, 58, 17)]);
        int risk = hazards.Risk(new WalkPoint(pos.x, pos.z, pos.y));
        var executor = warden.GetComponent<WardenExecutor>();
        bool loaded = warden.GetComponent<WardenEquipment>().Loaded;
        int water = post.Inventory.AmountInStock("Water");
        Debug.Log(FormattableString.Invariant($"VENT tick={clock.LastTick} power={fan.Power} phase={executor.Phase} reason={executor.ResponseReason} water={water} loaded={loaded} x={pos.x:R} y={pos.z:R} z={pos.y:R} risk={risk} fire={PackedCell.BurningLevel(data.Cells[root])} smoke={string.Join(",", line)} grades={string.Join(",", grades)} risks={string.Join(",", risks)} verge={verge.Smoke},{verge.SmokeContamination}"));
        if (step == 8) FrameWatch.Screenshot(FileAt("crossing.png"));
        if (step < 48) return;
        checkpoint("after");
        quit();
    }
}
#endif
