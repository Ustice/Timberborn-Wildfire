using System.IO;
using Timberborn.CameraSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal sealed class StationReview
{
    private readonly WardenStation station;
    private readonly bool follow;
    private readonly Transform tab;
    private int prior = -1, held;
    private bool full, used, replenished, empty;

    internal StationReview(WardenStation station, bool follow)
    {
        this.station = station;
        this.follow = follow;
        tab = station.Transform.Find("#Finished/Scene Collection/#WaterLevel");
    }

    internal void Inspect(CameraService camera, int frames)
    {
        int units = station.Inventory.AmountInStock(WardenEquipment.WaterId);
        if (units != prior) { prior = units; held = 0; }
        if (follow)
        {
            var center = station.Transform.TransformPoint(new Vector3(1.5f, 1.05f, 1.5f));
            int angle = frames < 70 ? 170 : frames < 80 ? 188 : frames < 90 ? 156 : 195;
            camera.RestoreState(new CameraState(center, -5.56f, angle, 13));
            if (frames >= 95)
                camera.RestoreState(new CameraState(station.Transform.TransformPoint(new Vector3(.71f, .88f, 2.05f)), -7.3f, 193, 9));
            if (frames is 66 or 76 or 86 or 94 or 104)
                ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, $"station-{frames}.png"));
        }
        // Allow a late presentation update after an inventory event.
        if (++held != 3) return;
        float expected = .52f + .036f * units;
        Debug.Log($"GAUGE stock={units} local={tab.localPosition} world={tab.position}");
        if (!tab.gameObject.activeInHierarchy || !tab.GetComponent<MeshFilter>().sharedMesh ||
            Mathf.Abs(tab.localPosition.y - expected) > .001f)
            throw new InvalidDataException("Station gauge disagrees with stored water");
        if (follow && frames >= 95)
            ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, $"stock-{frames}-{units}.png"));
        empty |= units == 0;
        if (units == 20 && used) replenished = true;
        if (units == 19 && full) used = true;
        if (units == 20) full = true;
    }

    internal void Finish(string mode)
    {
        if (mode == "empty")
        {
            if (!empty) throw new InvalidDataException("Missing empty station");
            Debug.Log($"GAUGE verified empty=True full={full}");
            return;
        }
        bool paused = mode == "pause";
        if (!full || used == paused || replenished == paused) throw new InvalidDataException("Unexpected refill");
        Debug.Log($"GAUGE verified used={used} replenished={replenished}");
    }
}
