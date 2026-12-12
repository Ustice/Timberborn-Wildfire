using System;

namespace Wildfire.Core
{
    public static class CanopyHeat
    {
        // The air sample spans two cubic tiles per tree. Allocate the previous
        // 1.2 transfer coefficient over that volume. A shader step removes this
        // fraction of the *mean surplus*, distributed in proportion to local heat.
        public const float Uptake = (float)(TreeFuel.StepSeconds * 1.2 / 2);

        public static double Radiation(double cardinal, double diagonal) =>
            TreeFuel.StepSeconds * .39 * (cardinal + .35 * diagonal);
    }
}
