namespace Wildfire.Core.Tests;

public sealed class DemolitionSmokeTests
{
    [Fact]
    public void DemolitionAddsOnlyLightSmokeEvenWhenThereIsAshOrSteam()
    {
        var air = WildfireTransportFieldState.Empty with { Ash = 2, AshContamination = 5, Steam = 3 };
        Assert.Equal(new FireSimChange(17, SetSmoke: 3), DemolitionSmoke.At(17, air));
    }

    [Fact]
    public void AnExistingPlumeIsNeverThinnedEnrichedOrCleanedByDemolition()
    {
        for (byte density = 1; density <= 7; density++)
            for (byte toxicity = 0; toxicity <= 7; toxicity++)
                Assert.Null(DemolitionSmoke.At(12, WildfireTransportFieldState.Empty with
                    { Smoke = density, SmokeContamination = toxicity }));
    }
}
