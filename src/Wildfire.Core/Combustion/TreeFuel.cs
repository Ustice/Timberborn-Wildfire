using System;

namespace Wildfire.Core
{
    public enum PineDamage { Intact, Scorched, Exhausted }

    // Rate belongs to the completed step and drives neighboring trees on resume.
    public readonly struct TreeFuelState
    {
        public double Initial { get; }
        public double Remaining { get; }
        public double Heat { get; }
        public double Moisture { get; }
        public double Rate { get; }

        public TreeFuelState(double remaining, double heat, double moisture, double rate, double initial = TreeFuel.Capacity)
        {
            if (!(initial >= 0 && initial <= TreeFuel.Capacity))
                throw new ArgumentOutOfRangeException(nameof(initial));
            if (!(remaining >= 0 && remaining <= initial))
                throw new ArgumentOutOfRangeException(nameof(remaining));
            if (!double.IsFinite(heat) || heat < 0)
                throw new ArgumentOutOfRangeException(nameof(heat));
            if (!(moisture >= 0 && moisture <= 1))
                throw new ArgumentOutOfRangeException(nameof(moisture));
            if (!(rate >= 0 && rate <= 1))
                throw new ArgumentOutOfRangeException(nameof(rate));
            Initial = initial;
            Remaining = remaining;
            Heat = heat;
            Moisture = moisture;
            Rate = rate;
        }
    }

    // Normalized supply to living roots, distinct from standing water.
    // The adapter converts its own soil units. Zero is a dry or dead root.
    public readonly struct RootSupply
    {
        public static readonly RootSupply Full = new RootSupply(1);
        public float Fraction { get; }

        public RootSupply(float fraction)
        {
            if (!(fraction >= 0 && fraction <= 1))
                throw new ArgumentOutOfRangeException(nameof(fraction));
            Fraction = fraction;
        }
    }

    // Experimental game units. One call advances 25 ms. Water depth is measured
    // at the fuel's base inside its own connected vertical interval.
    public sealed class TreeFuel
    {
        public const double StepSeconds = .025;
        public const double Capacity = 14;
        public const double IgnitionHeat = .45;
        private const double LivingMoisture = .4;
        private const double AirDrying = .018;
        // In cool air a living pine on moist ground holds its initial moisture.
        private const double RootUptake = AirDrying * LivingMoisture / (1 - LivingMoisture);
        public double Initial { get; }
        public double Remaining { get; private set; }
        public double Heat { get; private set; }
        public double Moisture { get; private set; }
        public double Rate { get; private set; }

        public double Spent => Initial - Remaining;
        // A newly planted zero-growth tree has no biomass to lose.
        public PineDamage Damage => Spent == 0 ? PineDamage.Intact :
            Remaining == 0 ? PineDamage.Exhausted : PineDamage.Scorched;

        public TreeFuel() : this(new TreeFuelState(Capacity, 0, 0, 0)) { }

        public TreeFuel(TreeFuelState state)
        {
            Initial = state.Initial;
            Remaining = state.Remaining;
            Heat = state.Heat;
            Moisture = state.Moisture;
            Rate = state.Rate;
        }

        // Initial conditions only. Native growth never replenishes a burned tree.
        public static TreeFuelState InitialPine(double growth, bool dead)
        {
            if (!(growth >= 0 && growth <= 1))
                throw new ArgumentOutOfRangeException(nameof(growth));
            return new TreeFuelState(Capacity * growth, 0, dead ? 0 : LivingMoisture, 0, Capacity * growth);
        }

        public TreeFuelState Capture() => new TreeFuelState(Remaining, Heat, Moisture, Rate, Initial);

        public void Step(double localDepth, double externalHeat = 0, RootSupply roots = default)
        {
            if (!double.IsFinite(localDepth) || !double.IsFinite(externalHeat) ||
                localDepth < 0 || externalHeat < 0)
                throw new ArgumentOutOfRangeException();
            double contact = Math.Min(1, localDepth);
            // The host supplies living roots only. Standing water can wet the
            // fuel faster. Only direct contact contributes to surface cooling.
            double uptake = Remaining > 0 ? Math.Max(contact, RootUptake * roots.Fraction) : contact;
            double drying = AirDrying + .12 * Heat;
            Moisture = Math.Clamp(Moisture + StepSeconds * (uptake * (1 - Moisture) - drying * Moisture), 0, 1);
            Heat += externalHeat;
            double intensity = Math.Clamp((Heat - IgnitionHeat) * 3, 0, 1) * (1 - Moisture);
            // Exhaustion is a discrete event. Reconstructing the last debit
            // from its rate can leave a tiny positive or negative balance.
            double availableRate = Remaining / StepSeconds;
            Rate = Math.Min(availableRate, intensity);
            Remaining = Rate == availableRate ? 0 : Math.Max(0, Remaining - Rate * StepSeconds);
            Heat = Math.Max(0, Heat + StepSeconds * (1.4 * Rate - (.75 + contact * (1 + contact)) * Heat - .3 * Moisture));
        }
    }
}
