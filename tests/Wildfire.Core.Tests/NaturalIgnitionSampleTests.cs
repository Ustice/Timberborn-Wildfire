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
