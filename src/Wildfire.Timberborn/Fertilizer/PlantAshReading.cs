using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Potential growth benefit at the plant's soil cell, independent of the pending order.</summary>
internal readonly record struct PlantAshReading(byte Strength, bool Tainted)
{
    internal static PlantAshReading Read(uint packed)
    {
        var state = WildfireTransportFieldState.Unpack(packed);
        return state.Ash is > 0 and <= TimberbornAshFieldService.MaxStrength
            ? new(state.Ash, state.AshContamination != 0)
            : default;
    }

    internal float BonusPercent => Tainted ? 0 : 100f * (TimberbornAshFieldEntry.CleanGrowthMultiplier(Strength) - 1);
}
