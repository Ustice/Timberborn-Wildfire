using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class PlantAshReadingTests
{
    [Fact]
    public void OutOfRangeAshInRawFieldDoesNotPromiseGrowth()
    {
        // Pack clamps authoring inputs to three. Feed the invalid transport word directly.
        Assert.Equal(default, PlantAshReading.Read(7u << 9));
    }

    [Theory]
    [InlineData(0, 0, 0, false, 0)]
    [InlineData(1, 0, 1, false, 3.33333)]
    [InlineData(2, 0, 2, false, 6.66667)]
    [InlineData(3, 0, 3, false, 10)]
    [InlineData(1, 1, 1, true, 0)]
    [InlineData(3, 7, 3, true, 0)]
    public void OnlyValidCleanDepositsOfferGrowth(byte ash, byte contamination, byte expected, bool tainted, float bonus)
    {
        var transport = WildfireTransportFieldState.Empty with { Ash = ash, AshContamination = contamination, Smoke = 3, SmokeContamination = 7 };
        var reading = PlantAshReading.Read(transport.Pack());
        Assert.Equal(expected, reading.Strength);
        Assert.Equal(tainted, reading.Tainted);
        Assert.Equal(bonus, reading.BonusPercent, 3);
    }
}
