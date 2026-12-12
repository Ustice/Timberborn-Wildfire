using System;

namespace Wildfire.Core
{
    // One settled mixture. Store the two extensive quantities so combining
    // deposits weights the concentration by mass, including tiny arrivals.
    public readonly struct AshDeposit
    {
        public double Mass { get; }
        public double Tagged { get; }
        public double Fraction => Mass == 0 ? 0 : Tagged / Mass;

        public AshDeposit(double mass, double tagged)
        {
            if (!(mass >= 0 && double.IsFinite(mass)))
                throw new ArgumentOutOfRangeException(nameof(mass));
            if (!(tagged >= 0 && tagged <= mass))
                throw new ArgumentOutOfRangeException(nameof(tagged));
            Mass = mass;
            Tagged = tagged;
        }

        public AshDeposit Combine(AshDeposit other) =>
            new AshDeposit(Mass + other.Mass, Tagged + other.Tagged);

        // A partial pickup cannot selectively leave the contaminated part.
        public (AshDeposit Taken, AshDeposit Left) Collect(double capacity)
        {
            if (!(capacity >= 0 && double.IsFinite(capacity)))
                throw new ArgumentOutOfRangeException(nameof(capacity));
            if (capacity >= Mass) return (this, default);
            if (capacity == 0) return (default, this);
            double remaining = Mass - capacity;
            // Compute the smaller portion first to avoid cancellation when
            // there is very little material in one of the two portions.
            if (capacity < remaining)
            {
                double part = capacity * Fraction;
                return (new AshDeposit(capacity, part), new AshDeposit(remaining, Tagged - part));
            }
            double rest = remaining * Fraction;
            return (new AshDeposit(capacity, Tagged - rest), new AshDeposit(remaining, rest));
        }
    }
}
