namespace Wildfire.Core.Tests;

public sealed class NaturalIgnitionSampleTests
{
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(8, 2000, 8, 56)]
    [InlineData(1, 211, 1, 63)]
    [InlineData(0, 799, 0, 64)]
    [InlineData(200, 2, 62, 2)]
    [InlineData(200, 0, 64, 0)]
    [InlineData(63, 1, 63, 1)]
    [InlineData(9, 57, 8, 56)]
    public void UnusedPlacesReturnToTheOtherGroup(int shops, int plants, int buildings, int trees)
    {
        var sample = NaturalIgnitionSample.At(uint.MaxValue, shops, plants);
        Assert.Equal(buildings, sample.Workshops.Count);
        Assert.Equal(trees, sample.Vegetation.Count);
        Assert.Equal(Math.Min(64, shops + plants), buildings + trees);
    }

    [Fact]
    public void NoWorkshopsPreservesTheDroughtPineWindow()
    {
        var sample = NaturalIgnitionSample.At(34, 0, 799);
        Assert.Equal(new IgnitionWindow(578, 64), sample.Vegetation);
    }

    [Theory]
    [InlineData(16, 2000, 8)]  // two full batches
    [InlineData(12, 2000, 8)]  // last four share a window with the first four
    [InlineData(48, 54, 10)]   // unused vegetation places change the stride
    [InlineData(64, 2000, 8)]
    [InlineData(17, 2000, 8)]
    public void WorkshopsCoverEveryHourEvenlyWithoutSkippingASweep(int shops, int plants, int batch)
    {
        // Count inspections before any activity, moisture or chance checks.
        var visits = new int[shops, 24];
        var last = new int[shops];
        int sweep = (shops + batch - 1) / batch;
        for (int check = 1; check <= 24 * shops; check++)
        {
            var window = NaturalIgnitionSample.At((uint)check, shops, plants).Workshops;
            Assert.Equal(batch, window.Count);
            for (int i = 0; i < batch; i++)
            {
                int owner = (window.Start + i) % shops;
                Assert.InRange(check - last[owner], 1, sweep + 1);
                last[owner] = check;
                visits[owner, check % 24]++;
            }
        }
        foreach (int count in visits) Assert.Equal(batch, count);
    }

    [Fact]
    public void FullWorkshopSweepsDoNotLockSomeOwnersToNightShifts()
    {
        // At 480 steps per opportunity and 460.8 per day the hour repeats every 24 checks.
        const int count = 24 * 8;
        var hours = Enumerable.Range(0, count).Select(_ => new HashSet<uint>()).ToArray();
        for (uint sweep = 0; sweep < 24; sweep++)
        {
            var seen = new HashSet<int>();
            for (uint hour = 0; hour < 24; hour++)
            {
                var group = NaturalIgnitionSample.At(1 + sweep * 24 + hour, count, 2000).Workshops;
                for (int i = 0; i < group.Count; i++)
                {
                    int owner = (group.Start + i) % count;
                    Assert.True(seen.Add(owner));
                    hours[owner].Add(hour);
                }
            }
            Assert.Equal(count, seen.Count);
        }
        Assert.All(hours, visits => Assert.Equal(24, visits.Count));
    }
}
