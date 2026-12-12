using System;

namespace Wildfire.Core
{
    // Distances come from the host's walkable paths. Prefer an earlier pour.
    // A full bucket halves walking speed. Break ties by the walk home, then
    // keep the first candidate (the adapter enumerates in coordinate order).
    public readonly struct BucketRoute
    {
        private readonly double arrival;
        private readonly double home;

        public BucketRoute(double fetch, double carry, double home)
        {
            if (!Valid(fetch) || !Valid(carry) || !Valid(home))
                throw new ArgumentOutOfRangeException(nameof(fetch), "Expected finite walk distances.");
            arrival = fetch + 2 * carry;
            this.home = home;
        }

        private static bool Valid(double length) => double.IsFinite(length) && length >= 0;

        public bool FasterThan(BucketRoute? other) =>
            other is not { } best || arrival < best.arrival || (arrival == best.arrival && home < best.home);
    }

    // A walk can cut a burning corner even when both endpoints and all sampled
    // waypoints are safe. Test the entire segment against the closed tile square.
    // Fire in this single-surface grove excludes the whole vertical column.
    public readonly struct BurningColumn
    {
        private readonly int x, y;

        public BurningColumn(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public bool Crosses(double fromX, double fromY, double toX, double toY) =>
            Entry(fromX, fromY, toX, toY).HasValue;

        public double? Entry(double fromX, double fromY, double toX, double toY)
        {
            double enter = 0, exit = 1;
            return Clip(fromX - x, toX - fromX, ref enter, ref exit)
                && Clip(fromY - y, toY - fromY, ref enter, ref exit) ? enter : null;
        }

        private static bool Clip(double start, double change, ref double enter, ref double exit)
        {
            if (change == 0) return start >= 0 && start <= 1;
            double a = -start / change, b = (1 - start) / change;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return enter <= exit;
        }
    }
}
