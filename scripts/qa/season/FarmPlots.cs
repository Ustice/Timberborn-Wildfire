using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Fertilizer;
using UnityEngine.UIElements;
using Timberborn.BlockSystem;
using Timberborn.Growing;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// Track the original plants. Harvest followed by replanting must not start
// another set of readings or silently repeat a fertilizer order.
internal sealed class FarmPlots
{
    private readonly IDayNightCycle clock;
    private readonly TimberbornFertilizeDesignationService orders;
    private readonly List<Plot> plants = new();
    private int frame, shots;
    private long lastRevision = -1;
    private string lastLabel;

    private sealed class Plot(BlockObject plant, int cell)
    {
        internal readonly BlockObject Plant = plant;
        internal readonly int Cell = cell;
        internal readonly Growable Crop = plant.GetComponent<Growable>();
        internal string Last;
    }

    internal FarmPlots(IDayNightCycle clock, TimberbornFertilizeDesignationService orders,
        Func<string, int, int, BlockObject> find, bool mark)
    {
        this.clock = clock;
        this.orders = orders;
        if (orders.FertilizeDesignationCount != 0) throw new InvalidDataException("Existing orders");
        for (int y = 71; y <= 72; y++)
        for (int x = 64; x <= 65; x++)
        {
            var plot = new Plot(find("Kohlrabi", x, y), x + 128 * (y + 128 * 16));
            if (!plot.Crop.GrowthInProgress) throw new InvalidDataException("Expected young kohlrabi");
            if (mark) orders.AddFertilizeDesignation(plot.Cell);
            plants.Add(plot);
        }
    }

    private static Label Label(FertilizerWorkplaceFragment panel, string name) =>
        (Label)typeof(FertilizerWorkplaceFragment).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(panel);

    private void ReadPanel(FertilizerWorkplaceFragment panel, long revision)
    {
        var summary = Label(panel, "_orders");
        if (summary?.panel == null || summary.parent.style.display.value == DisplayStyle.None) return;
        var text = summary.text + " / " + Label(panel, "_supply").text;
        if (lastLabel == text) return;
        lastLabel = text;
        Debug.Log($"PLOT_PANEL revision={revision} {text}");
        if (++shots <= 9)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"farm-{shots}.png"));
    }

    internal void Observe(Action<string> checkpoint, SpeedManager speed, FireSafetyField field, FertilizerWorkplaceFragment panel)
    {
        long revision = field.Revision;
        ReadPanel(panel, revision);
        if (++frame == 16) FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "plots.png"));
        if (frame == 23)
        {
            checkpoint("selected");
            speed.ChangeSpeed(3);
        }
        if (revision == lastRevision) return;
        lastRevision = revision;
        var snapshot = IncidentWatch.ReadField(field);
        foreach (var plot in plants)
        {
            bool pending = orders.HasFertilizeDesignation(plot.Cell) &&
                (snapshot.TransportFields[plot.Cell] >> 9 & 63) != 1;
            string stage = !plot.Plant || !plot.Plant.Positioned ? "gone" : plot.Crop.IsGrown ? "ripe" : "growing";
            uint ash = (snapshot.TransportFields[plot.Cell] >> 9) & 63;
            string state = $"pending={pending} stage={stage} ash={ash}";
            if (plot.Last == state) continue;
            plot.Last = state;
            Debug.Log(FormattableString.Invariant($"PLOT cell={plot.Cell} day={clock.DayNumber} time={clock.DayProgress:R} revision={revision} {state}"));
        }
    }
}
