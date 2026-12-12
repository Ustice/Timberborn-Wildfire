#nullable enable
using System;
using System.IO;

namespace Wildfire.Research;

// The recorded paths are a fixture, not a settlement pathfinding service.
// Each time is measured from dispatch, in Timberborn ticks.
internal sealed class PondRoutes
{
    private readonly int[] runners, relay;

    internal PondRoutes(string[] rows)
    {
        if (rows.Length != 2) throw new InvalidDataException("Expected both pond routes");
        runners = Read(rows[0], "bucket0");
        relay = Read(rows[1], "bucket1");
    }

    private static int[] Read(string row, string name)
    {
        var parts = row.Split(',');
        if (parts.Length != 32 || parts[0] != "23" || parts[1] != name)
            throw new InvalidDataException("Expected 30 measured deliveries over 23 tiles");
        var times = new int[30];
        for (int i = 0; i < times.Length; ++i)
        {
            if (!int.TryParse(parts[i + 2], out int tick) || tick <= (i == 0 ? 0 : times[i - 1]) || tick > 688)
                throw new InvalidDataException("Unordered or late delivery");
            times[i] = tick;
        }
        return times;
    }

    internal PondOrder Assign(bool pass, int units, int delayTicks, int outlet = 0) =>
        new(pass ? relay : runners, units, delayTicks, outlet);

    internal PondOrder AtSpark(bool pass, int units, int delayTicks) =>
        new(pass ? relay : runners, units, delayTicks, null);
}

internal sealed class PondOrder
{
    private readonly int[] arrivals;
    private readonly int delay;
    private int previous = -1;
    private int dispatch = -1;
    internal const int Spark = 110;
    internal int OutletTile { get; }
    internal bool Direct => OutletTile == Spark;
    internal int Limit { get; }
    internal int Delivered { get; private set; }
    internal bool Denied { get; private set; }
    internal bool Finished => Denied || Delivered == Limit;
    internal int? Next => Finished || dispatch < 0 ? null : dispatch + arrivals[Delivered];

    // Local coordinates in the isolated 32-column forest. The row
    // closest to the spark comes first, left to right.
    internal static int Tile(int outlet)
    {
        if (outlet is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(outlet));
        return 11 + outlet % 3 + 32 * (9 + outlet / 3);
    }

    internal PondOrder(int[] arrivals, int units, int delayTicks, int? outlet)
    {
        OutletTile = outlet.HasValue ? Tile(outlet.Value) : Spark;
        if (units < 0 || units > arrivals.Length) throw new ArgumentOutOfRangeException(nameof(units));
        if (delayTicks is not (0 or 50 or 100)) throw new ArgumentOutOfRangeException(nameof(delayTicks));
        this.arrivals = arrivals;
        Limit = units;
        delay = delayTicks;
    }

    // Observe the previous exchange at the start of this host tick. The
    // native water change becomes visible on the next completed tick.
    internal void Advance(int tick, bool burning, Func<bool> deliver)
    {
        if (tick != previous + 1) throw new InvalidOperationException("Skipped or repeated pond tick");
        previous = tick;
        if (burning && dispatch < 0) dispatch = tick + delay;
        if (Next != tick) return;
        if (deliver()) Delivered++;
        else Denied = true;
    }
}
