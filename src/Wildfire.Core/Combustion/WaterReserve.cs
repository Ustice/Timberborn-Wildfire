using System;

namespace Wildfire.Core
{
    // An emergency release is all or nothing. Host reservations take priority,
    // then the settlement's protected supply. All values use stored goods.
    public readonly struct WaterReserve
    {
        public int Protected { get; }

        public WaterReserve(int minimum)
        {
            if (minimum < 0) throw new ArgumentOutOfRangeException(nameof(minimum));
            Protected = minimum;
        }

        public bool CanRelease(int unreserved, int cost)
        {
            if (unreserved < 0) throw new ArgumentOutOfRangeException(nameof(unreserved));
            if (cost <= 0) throw new ArgumentOutOfRangeException(nameof(cost));
            return unreserved - Protected >= cost;
        }
    }
}
