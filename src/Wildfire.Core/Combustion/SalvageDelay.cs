using System;

namespace Wildfire.Core
{
    // A settlement rule for a single fixed stand. It delays the appearance
    // of salvage jobs. It does not predict extinction or constrain travel.
    public sealed class SalvageDelay
    {
        private const int QuietExchanges = 20;
        private int previousTick, quiet;
        private double previousSpent;

        public bool Observe(int tick, GroveFuel fuel)
        {
            if (tick != previousTick + GroveCooling.Interval)
                throw new ArgumentException("Expected every four-step exchange", nameof(tick));

            double spent = 0;
            bool hot = false;
            for (int i = 0; i < GroveFuel.Count; i++)
            {
                var tree = fuel[i];
                if (tree == null) continue;
                spent += tree.Spent;
                hot |= tree.Rate > 0 || tree.Heat >= TreeFuel.IgnitionHeat;
            }
            if (spent < previousSpent) throw new InvalidOperationException("Fuel cohort changed");
            // Catch a burn that began and ended between observations.
            quiet = hot || spent == 0 || spent > previousSpent ? 0 : quiet + 1;
            previousTick = tick;
            previousSpent = spent;
            return quiet >= QuietExchanges;
        }
    }
}
