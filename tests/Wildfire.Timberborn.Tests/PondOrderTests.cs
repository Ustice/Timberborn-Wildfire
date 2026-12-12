using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public sealed partial class GroveTrialTests
{
    private static string[] CrewData() => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "crew.csv"));

    [Fact]
    public void CrewPlansOnlyRunOnTheFreshPond()
    {
        Mark("living-patch", "apply-mortality", "paced", "native-wind", "trace-pines", "forest",
            "export-aftermath", "export-scars", "wind.csv", "terrain", "ridge-pines", "root-water");
        Set("spark-tile", "22");
        Set("ash-source", "spark");
        Set("weather-start", "240");
        Set("tank-reserve", "160");
        Set("crew.csv", string.Join("\n", CrewData()));
        Assert.Throws<InvalidDataException>(() => Read());
        Mark("plan-pond");
        var trial = Read();
        Assert.NotNull(trial.Routes);
        Assert.True(trial.Planning && trial.TraceRoots && trial.Irrigation);
        Assert.False(trial.Traffic);
        for (int offset = 0; offset <= 240; offset += 30)
        {
            Set("weather-start", offset.ToString());
            var shifted = Read();
            Assert.Equal(offset / 30 * 50, shifted.OffsetTicks);
            Assert.Equal(3200, shifted.FinalStep);
        }
        Set("weather-start", "270");
        Assert.Throws<InvalidDataException>(() => Read());
        Set("weather-start", "240");
        Mark("pond-film");
        Assert.Throws<InvalidDataException>(() => Read());
    }

    [Fact]
    public void NeitherCrewLeavesBeforeTheAlarmOrExceedsItsBudget()
    {
        var routes = new PondRoutes(CrewData());
        foreach (bool relay in new[] { true, false })
            foreach (int delay in new[] { 0, 50, 100 })
                foreach (int units in new[] { 0, 1, 2, 3, 5, 10, 30 })
                {
                    var order = routes.Assign(relay, units, delay);
                    var delivered = new List<int>();
                    for (int tick = 0; tick < 800; tick++)
                    {
                        // A later flare must not restart the deployment clock.
                        order.Advance(tick, tick == 11 || tick == 26, () => { delivered.Add(tick); return true; });
                    }
                    var expected = Enumerable.Range(0, units).Select(i => 11 + delay + 16 + (relay ? 10 * i : i % 3 + 30 * (i / 3)));
                    Assert.Equal(expected, delivered);
                    Assert.Equal(units, order.Delivered);
                    Assert.True(order.Finished);
                    Assert.False(order.Denied);
                    Assert.Null(order.Next);
                }
    }

    [Fact]
    public void EveryOutletMapsToTheMatchingNativePondCell()
    {
        var routes = new PondRoutes(CrewData());
        Assert.Equal(NativeMoistureTests.Pond,
            Enumerable.Range(0, 6).Select(i => routes.Assign(false, 1, 0, i).OutletTile));
        Assert.Throws<ArgumentOutOfRangeException>(() => routes.Assign(true, 2, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => routes.Assign(true, 2, 0, 6));
    }

    [Fact]
    public void InterruptedDischargeCannotRetryOrSkipTheFailedDelivery()
    {
        var order = new PondRoutes(CrewData()).Assign(false, 3, 0);
        for (int t = 0; t <= 17; t++) order.Advance(t, t == 1, () => true);
        Assert.Equal(1, order.Delivered);
        Assert.Throws<InvalidOperationException>(() => order.Advance(17, false, () => true));
        Assert.Throws<InvalidOperationException>(() => order.Advance(19, false, () => true));
        order.Advance(18, false, () => false);
        order.Advance(19, true, () => throw new InvalidOperationException());
        Assert.True(order.Denied);
        Assert.Equal(1, order.Delivered);
    }

    [Fact]
    public void RejectInvalidRecordedRoutesAndBudgets()
    {
        var rows = CrewData();
        var routes = new PondRoutes(rows);
        Assert.Throws<ArgumentOutOfRangeException>(() => routes.Assign(false, 31, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => routes.Assign(false, 2, 1));
        Assert.Throws<InvalidDataException>(() => new PondRoutes([rows[0]]));
        Assert.Throws<InvalidDataException>(() => new PondRoutes([rows[1], rows[0]]));
        Assert.Throws<InvalidDataException>(() => new PondRoutes([rows[0].Replace("16,17,18", "16,16,18"), rows[1]]));
        Assert.Throws<InvalidDataException>(() => new PondRoutes([rows[0], rows[1].Replace(",306", ",900")]));
    }
}
