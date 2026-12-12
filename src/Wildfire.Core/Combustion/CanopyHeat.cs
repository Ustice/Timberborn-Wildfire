using System;

namespace Wildfire.Core
{
    // One tile between neighboring trunks. A compact approximation for radiant
    // exchange between adjacent crowns. Inputs are all from the previous step.
    public static class CanopyHeat
    {
        public static double Incoming(double fuelHeat, double airHeat, double cardinal, double diagonal)
        {
            double convection = 1.2 * Math.Max(0, airHeat - fuelHeat);
            double radiation = .39 * (cardinal + .35 * diagonal);
            return TreeFuel.StepSeconds * (convection + radiation);
        }
    }
}
