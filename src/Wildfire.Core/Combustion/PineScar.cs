using System;

namespace Wildfire.Core
{
    // Fuel loss between incidents. Active fires need a full simulation checkpoint.
    public readonly struct PineScar
    {
        public double Initial { get; }
        public double Remaining { get; }

        public PineScar(double initial, double remaining)
        {
            if (!(initial > 0 && initial <= TreeFuel.Capacity))
                throw new ArgumentOutOfRangeException(nameof(initial));
            if (!(remaining >= 0 && remaining < initial))
                throw new ArgumentOutOfRangeException(nameof(remaining));
            Initial = initial;
            Remaining = remaining;
        }

        public TreeFuelState Reapply(double growth, bool dead)
        {
            var native = TreeFuel.InitialPine(growth, dead);
            if (Initial == 0) throw new InvalidOperationException("Uninitialized pine scar");
            // Only new growth can add wood. Never revive exhausted fuel even
            // if the host reports a different size after the tree died.
            double added = Remaining == 0 || dead ? 0 : Math.Max(0, native.Initial - Initial);
            return new TreeFuelState(Remaining + added, 0, native.Moisture, 0, Initial + added);
        }
    }
}
