using System;

namespace Wildfire.Core
{
    // Experimental game units. One call advances 25 ms. Water depth is measured
    // at the fuel's base inside its own connected vertical interval.
    public sealed class TreeFuel
    {
        public const double StepSeconds = .025;
        public const double Capacity = 14;
        public double Remaining { get; private set; } = Capacity;
        public double Heat { get; private set; }
        public double Moisture { get; private set; }
        public double Rate { get; private set; }

        public void Step(double localDepth, double externalHeat = 0)
        {
            if (!double.IsFinite(localDepth) || !double.IsFinite(externalHeat) ||
                localDepth < 0 || externalHeat < 0)
                throw new ArgumentOutOfRangeException();
            double contact = Math.Min(1, localDepth);
            double drying = .018 + .12 * Heat;
            Moisture = Math.Clamp(Moisture + StepSeconds * (contact * (1 - Moisture) - drying * Moisture), 0, 1);
            Heat += externalHeat;
            double intensity = Math.Clamp((Heat - .45) * 3, 0, 1) * (1 - Moisture);
            Rate = Math.Min(Remaining / StepSeconds, intensity);
            Remaining -= Rate * StepSeconds;
            Heat = Math.Max(0, Heat + StepSeconds * (1.4 * Rate - (.75 + contact * (1 + contact)) * Heat - .3 * Moisture));
        }
    }
}
