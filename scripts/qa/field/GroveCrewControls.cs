using UnityEngine;

namespace Wildfire.Research;

public sealed partial class GroveBreakControls
{
    private static readonly int[] Limits = { 0, 1, 2, 3, 5, 10, 30 };
    private static readonly string[] Outlets = { "Near left", "Near mid", "Near right", "Far left", "Far mid", "Far right" };
    private int outlet;
    private bool relay, direct;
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
        GUI.Label(new Rect(16, 38, 300, 22), "Water crew replay     /     3 workers, 23 tiles");
        GUI.Label(new Rect(16, 62, 300, 22), "Wind at spark      " + atSpark);
        GUI.Label(new Rect(16, 84, 300, 22), nextWind);
        GUI.BeginGroup(new Rect(0, 46, 328, 456));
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
        if (Option(16, 258, 144, "Pond outlet", !direct)) direct = false;
        if (Option(168, 258, 144, "At the spark", direct)) direct = true;
        if (direct)
        {
            GUI.Label(new Rect(16, 306, 300, 52), "Pour every bucket at the first tree.\nWater flows freely from there.");
        }
        else
        {
            for (int i = 0; i < Outlets.Length; ++i)
                if (Option(16 + i % 3 * 101, i < 3 ? 336 : 298, 94, Outlets[i], outlet == i)) outlet = i;
        }
        int possible = Mathf.Min(units, Mathf.Max(0, available - reserve));
        GUI.Label(new Rect(16, 372, 300, 24), $"{available} free now     /     up to {possible} can go");
        GUI.color = Mint;
        bool start = GUI.Button(new Rect(16, 400, 296, 40), "Start trial");
        GUI.EndGroup();
        if (!start) return;
        Order = direct ? trial.Routes.AtSpark(relay, units, delay) : trial.Routes.Assign(relay, units, delay, outlet);
        string target = direct ? "spark" : outlet.ToString();
        selection = $"crew route={(relay ? "pass" : "run")} units={units} delay={delay} floor={reserve} outlet={target}";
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
