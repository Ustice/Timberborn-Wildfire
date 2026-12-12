using System;

namespace Wildfire.Core
{
    // Isolated, initially empty air only. Observe every four-step exchange
    // from step four. Never use this with incoming heat, a resumed field,
    // further sparks or smoke gameplay. No change to the visual simulation.
    public sealed class GroveCooling
    {
        public const int Interval = 4;
        private int previousTick;
        private double previousSpent;
        public double AirHeatLimit { get; private set; }

        public bool CanEnd(int tick, GroveFuel fuel, ReadOnlySpan<float> dose)
        {
            if (tick != previousTick + Interval || dose.Length != GroveFuel.Count)
                throw new ArgumentException("Expected consecutive four-step exchanges");

            double spent = 0, hottest = 0;
            bool burning = false;
            for (int i = 0; i < GroveFuel.Count; i++)
            {
                var tree = fuel[i];
                if (tree == null) continue;
                if (!(dose[i] >= 0) || !float.IsFinite(dose[i]))
                    throw new ArgumentOutOfRangeException(nameof(dose));
                spent += tree.Spent;
                burning |= tree.Rate > 0;
                if (tree.Remaining > 0)
                    hottest = Math.Max(hottest, tree.Heat + Interval * (double)dose[i]);
            }
            if (spent < previousSpent) throw new InvalidOperationException("Fuel cohort changed");

            // Four air steps retain at most (1 - .25 * .025)^4 ≈ .97523.
            // Ignore all uptake and escape, count new heat as if it arrived
            // on the last step and round the 3:1 emission factor upward.
            AirHeatLimit = .98 * AirHeatLimit + 3.01 * (spent - previousSpent);
            previousSpent = spent;
            previousTick = tick;
            // Even if one tree received all remaining heat at once, it must
            // stay below ignition. Leave a margin for floating-point transfer.
            return !burning && hottest + AirHeatLimit < TreeFuel.IgnitionHeat - .01;
        }
    }
}
