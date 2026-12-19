using Wildfire.Timberborn.Soap;

namespace Wildfire.Core.Tests;

public sealed class SoapMotionTests
{
    [Fact]
    public void SoapFloatsAndBurstsAtDifferentHeightsWithoutWetFurUpdates()
    {
        var motion = new SoapMotion();
        motion.Start(93);
        var last = new SoapFrame[SoapMotion.Count];
        var popped = new HashSet<int>();
        var heights = new List<float>();
        for (int tick = 0; tick < 240; tick++)
        {
            motion.Advance(true, 1f / 60, 1);
            for (int i = 0; i < last.Length; i++)
            {
                var now = motion.Sample(i);
                Assert.InRange(now.Alpha, 0, 1);
                if (last[i].Size > 0 && now.Size > 0)
                    Assert.True(now.Height >= last[i].Height);
                if (now.Burst && !last[i].Burst)
                {
                    Assert.True(now.Size > last[i].Size && last[i].Size > 0);
                    popped.Add(i);
                    heights.Add(now.Height);
                }
                if (now.Burst && last[i].Burst) Assert.True(now.Alpha < last[i].Alpha);
                last[i] = now;
            }
        }
        Assert.Equal(SoapMotion.Count, popped.Count);
        Assert.True(heights.Max() - heights.Min() > .25f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheShowerEmitsThroughoutALongVisit(float speed)
    {
        var motion = new SoapMotion();
        motion.Start(1);
        for (int frame = 0; frame < 1800; frame++)
        {
            Assert.Contains(Enumerable.Range(0, SoapMotion.Count), i =>
                motion.Sample(i) is { Burst: false, Size: > .05f });
            motion.Advance(true, 1f / 60, speed);
        }
    }

    [Fact]
    public void PausingFreezesTheCloudAndLeavingLetsOnlyExistingSudsFinish()
    {
        var motion = new SoapMotion();
        motion.Start(11);
        SoapFrame[] Frames() => Enumerable.Range(0, SoapMotion.Count).Select(motion.Sample).ToArray();
        var start = Frames();
        motion.Advance(true, .1f, 0);
        Assert.Equal(start, Frames());
        for (int tick = 0; tick < 60; tick++)
        {
            motion.Advance(false, .04f, 1);
            Assert.All(Frames().Skip(4), frame => Assert.Equal(0f, frame.Size));
        }
        Assert.All(Frames(), frame => Assert.Equal(0f, frame.Size));
        motion.Start(11);
        Assert.Equal(start, Frames());
    }
}
