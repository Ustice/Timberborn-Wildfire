using System;
using System.IO;
using Timberborn.Buildings;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Research;

// Let the installed player simulation make the ignition decision. Only
// the private settlement's fire clock has moved close to a winning roll.
public sealed partial class SparkWatch
{
    private static string BakeryPath => Path.Combine(GroveDrill.Directory, "bakery");
    public bool BakeryTrial { get; } = File.Exists(BakeryPath);
    private string bakery;
    private int reviewFrames;
    private bool checkpointed;
    private float deadline;

    public void ObserveBakery(Action<string> save, SpeedManager speed, Action quit, long revision, PlayerClock playerClock)
    {
        if (bakery == null)
        {
            bakery = File.ReadAllText(BakeryPath);
            save("opening");
            if (bakery is "recovery" or "production")
            {
                Select("Bakery.Folktails", 49, 42);
                deadline = Time.unscaledTime + 420;
                return;
            }
            deadline = Time.unscaledTime + 120;
            speed.ChangeSpeed(1);
            return;
        }
        if (Time.unscaledTime > deadline) throw new TimeoutException("Bakery trial stalled");
        if (bakery is "recovery" or "production")
        {
            if (bakery == "recovery") RecoverBakery(save, speed, revision);
            else ResumeBakery(save, speed, revision);
            if (checkpointed) { playerClock.Finish(); quit(); }
            return;
        }
        bool resumed = bakery is "dry" or "water";
        if (!checkpointed)
        {
            if (resumed) CompareWater(save, speed, revision);
            else ReviewRoll(save, speed, revision);
            return;
        }
        if (revision < (resumed ? 32 : 36)) return;
        save("end");
        playerClock.Finish();
        quit();
    }

    private void CompareWater(Action<string> save, SpeedManager speed, long revision)
    {
        if (revision < 5) return;
        if (revision != 5) throw new InvalidDataException("Missed the water comparison");
        save("before");
        // Adjacent tile. Only Timberborn moves water onto the burning floor.
        if (bakery == "water") liquid.AddCleanWater(new Vector3Int(48, 41, 5), 1f);
        checkpointed = true;
        speed.ChangeSpeed(1);
    }

    private void ReviewRoll(Action<string> save, SpeedManager speed, long revision)
    {
        if (revision < 3) return;
        if (revision == 3 && reviewFrames <= 15)
        {
            if (reviewFrames++ == 0)
            {
                save("before");
                Select("Bakery.Folktails", 49, 42, () =>
                {
                    if (bakery != "full") Output("Bread", -5);
                    if (bakery == "paused") selected.GetComponent<PausableBuilding>().Pause();
                });
                return;
            }
            if (reviewFrames < 16) return;
            Capture(bakery, bakery == "working" ? "Workshop" : "Idle");
            CheckStock("bakery-" + bakery, loc.T("Wildfire.Stock.Flour", 38, loc.T("Good.WheatFlour.PluralDisplayName")));
            selection.Unselect();
            save("review");
            speed.ChangeSpeed(1);
            return;
        }
        if (revision < 4) return;
        if (revision != 4 || reviewFrames != 16) throw new InvalidDataException("Missed bakery review");
        save("roll");
        checkpointed = true;
        speed.ChangeSpeed(1);
    }
}
