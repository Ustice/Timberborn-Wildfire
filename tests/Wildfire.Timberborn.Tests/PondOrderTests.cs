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
    public void ForestWatchRecordsOnlyTheTwoMinuteResponseInAnIsolatedDrill()
    {
        Mark("living-patch", "apply-mortality", "paced", "native-wind", "trace-pines", "forest",
            "export-aftermath", "export-scars", "wind.csv", "terrain", "ridge-pines", "root-water",
            "trace-traffic", "watch-film");
        Set("spark-tile", "22");
        Set("ash-source", "spark");
        Set("weather-start", "240");
        Assert.Throws<InvalidDataException>(() => Read());
        Mark("runner");
        Assert.Throws<InvalidDataException>(() => Read());
        Mark("watch");
        var trial = Read();
        Assert.True(trial.Watch && trial.Runner);
        Assert.Equal(Enumerable.Range(1, 200).Select(t => t * 4),
            Enumerable.Range(0, 3201).Where(trial.CaptureFrame));
        Mark("plan-pond");
        Assert.Throws<InvalidDataException>(() => Read());
    }

    [Fact]
    public void LauncherRequiresExactlyOneOrderOrContinuation()
    {
        string[] modes = ["plan-break", "plan-pond", "follow-burn", "follow-crew", "irrigation", "recover-log", "runner"];
        Assert.False(GroveTrial.HasOneDrillMode(folder.FullName));
        foreach (string mode in modes)
        {
            Mark(mode);
            Assert.True(GroveTrial.HasOneDrillMode(folder.FullName));
            foreach (string other in modes.Where(name => name != mode))
            {
                Mark(other);
                Assert.False(GroveTrial.HasOneDrillMode(folder.FullName));
                File.Delete(Path.Combine(folder.FullName, other));
            }
            File.Delete(Path.Combine(folder.FullName, mode));
        }
    }

    [Fact]
    public void DryContinuationFreezesTheWindAndCannotOrderOrReignite()
    {
        Mark("living-patch", "apply-mortality", "paced", "native-wind", "trace-pines", "forest",
            "export-aftermath", "export-scars", "wind.csv", "terrain", "ridge-pines", "follow-crew");
        Set("ash-source", "spark");
        Set("spark-tile", "22");
        for (int seconds = 0; seconds <= 240; seconds += 30)
        {
            Set("weather-start", seconds.ToString());
            var trial = Read();
            foreach (string? invalid in new[] { null, "", "240,-1", "40,142", "dry-pond-v2" })
                Assert.Throws<InvalidDataException>(() => trial.RestoreBurnPlan(invalid));
            trial.RestoreBurnPlan("dry-pond-v1");
            Assert.Equal("dry-pond-v1", trial.EncodeBurnPlan());
            Assert.True(trial.Continuing);
            Assert.False(trial.Planning || trial.Irrigation || trial.TraceRoots || trial.RootWater);
            Assert.Null(trial.Routes);
            Assert.Null(trial.Reserve);
            Assert.Equal(3200, trial.IncidentStep);
            Assert.Equal(6400, trial.FinalStep);
            Assert.True(trial.SparkStep < trial.IncidentStep);
            Assert.Equal(3196, trial.WindStep(3200));
            Assert.Equal(3196, trial.WindStep(6396));
        }
        Set("weather-start", "210");
        foreach (string extra in new[] { "follow-burn", "plan-pond", "crew.csv", "root-water",
            "save-incident", "plan-break", "tank-reserve", "trace-traffic" })
        {
            Mark(extra);
            Assert.Throws<InvalidDataException>(() => Read());
            File.Delete(Path.Combine(folder.FullName, extra));
        }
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
    public void TheDirectNozzleTargetsTheOriginalPineForTheWholeOrder()
    {
        var routes = new PondRoutes(CrewData());
        foreach (bool pass in new[] { false, true })
        {
            var pond = routes.Assign(pass, 30, 100);
            var direct = routes.AtSpark(pass, 30, 100);
            Assert.False(pond.Direct);
            Assert.True(direct.Direct);
            for (int t = 0; t < 800; t++)
            {
                Assert.Equal(pond.Next, direct.Next);
                pond.Advance(t, t == 11, () => true);
                direct.Advance(t, t == 11, () => {
                    Assert.Equal(GroveTrial.ForestIndex(22), direct.OutletTile);
                    return true;
                });
            }
            Assert.Equal(30, direct.Delivered);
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
