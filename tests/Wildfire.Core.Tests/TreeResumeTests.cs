namespace Wildfire.Core.Tests;

public class TreeResumeTests
{
    [Fact]
    public void ResumeWetBurnWithSameNeighborExposure()
    {
        int source = 2 * GroveFuel.Width + 2;
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        var original = new GroveFuel();
        original.Plant(2, 2);
        original.Plant(3, 2);
        water[source] = .25;
        for (int i = 0; i < 30; i++)
            original.Step(water, dose, i == 0 ? source : -1);

        var resumed = new GroveFuel();
        Assert.True(original[source]!.Rate > 0);
        for (int i = 0; i < 2; i++)
            resumed.Restore(2 + i, 2, original[source + i]!.Capture());

        water[source] = 0;
        for (int t = 0; t < 1200; t++)
        {
            original.Step(water, dose);
            resumed.Step(water, dose);
            for (int i = source; i <= source + 1; i++)
                Assert.Equal(original[i]!.Capture(), resumed[i]!.Capture());
        }
        Assert.Equal(0, resumed[source + 1]!.Remaining);
    }

    [Fact]
    public void LastBurnStepRadiatesOnceWithoutRestoringSpentFuel()
    {
        var grove = new GroveFuel();
        grove.Restore(2, 2, new TreeFuelState(0, 1, 0, .5));
        grove.Plant(3, 2);
        int source = 2 * GroveFuel.Width + 2;
        grove.Step(new double[GroveFuel.Count], new float[GroveFuel.Count]);
        Assert.Equal(0, grove[source]!.Remaining);
        Assert.Equal(0, grove[source]!.Rate);
        Assert.True(grove[source + 1]!.Heat > 0);
    }

    [Fact]
    public void InvalidSnapshotsFailAtInput()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreeFuelState(15, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreeFuelState(0, double.PositiveInfinity, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreeFuelState(0, 0, double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreeFuelState(0, 0, 0, -.01));
    }
}
