using UnityEngine;

namespace Wildfire.Research;

public sealed partial class GroveBreakControls
{
    private static readonly int[] Limits = { 0, 1, 2, 3, 5, 10, 30 };
    private bool relay;
    private int reserve = 120, delay, units = 2;
    internal PondOrder Order { get; private set; }

    private static bool Option(int x, int y, int width, string label, bool chosen)
    {
        GUI.color = chosen ? Mint : Color.white;
        bool click = GUI.Button(new Rect(x, y, width, 34), label);
        GUI.color = Color.white;
        return click;
    }

    private void Crew()
    {
        GUI.Label(new Rect(16, 38, 300, 22), "Pond crew replay     /     3 workers, 23 tiles");
        if (Option(16, 66, 144, "Runners", !relay)) relay = false;
        if (Option(168, 66, 144, "Pass buckets", relay)) relay = true;
        if (Option(16, 106, 94, "First flame", delay == 0)) delay = 0;
        if (Option(117, 106, 94, "+30 s", delay == 50)) delay = 50;
        if (Option(218, 106, 94, "+60 s", delay == 100)) delay = 100;
        GUI.Label(new Rect(16, 148, 300, 22), "Maximum water to deliver");
        for (int i = 0; i < Limits.Length; i++)
            if (Option(16 + i * 43, 174, 38, Limits[i].ToString(), units == Limits[i])) units = Limits[i];
        if (Option(16, 218, 144, "Protect 120", reserve == 120)) reserve = 120;
        if (Option(168, 218, 144, "Protect 160", reserve == 160)) reserve = 160;
        int possible = Mathf.Min(units, Mathf.Max(0, available - reserve));
        GUI.Label(new Rect(16, 263, 300, 24), $"{available} free now     /     up to {possible} can go");
        GUI.color = Mint;
        if (!GUI.Button(new Rect(16, 303, 296, 40), "Start trial")) return;
        Order = trial.Routes.Assign(relay, units, delay);
        selection = $"crew route={(relay ? "pass" : "run")} units={units} delay={delay} floor={reserve}";
        Submitted = true;
    }

    private string CrewStatus()
    {
        string count = $"{Order.Delivered} / {Order.Limit} delivered";
        if (Order.Denied) return count + "     /     reserve reached";
        if (Order.Finished) return count + "     /     done";
        return Order.Next is int next
            ? $"{count}     /     next at {next * .6f:0.0} s"
            : "Waiting for the first flame";
    }
}
