using Wildfire.Core;
using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class FireSoundsTests
{
    [Fact]
    public void AmbientLayersLoopAtDifferentPeriodsWithHeadroom()
    {
        var crackle = Loop(FireSounds.Crackle);
        var roar = Loop(FireSounds.Roar);
        var gust = Loop(FireSounds.Gust);
        Assert.True(crackle.Length < roar.Length && roar.Length < gust.Length);
        Assert.True(Brightness(crackle) > Brightness(gust) && Brightness(gust) > Brightness(roar));
        float peak = .4f * crackle.Max(Math.Abs) + .76f * roar.Max(Math.Abs) + .42f * gust.Max(Math.Abs);
        Assert.True(peak < 1f);

        static float[] Loop(Func<float[]> generate)
        {
            var samples = CheckClip(generate);
            Assert.InRange(Math.Abs(samples[^1] - samples[0]), 0f, .1f);
            Assert.InRange(Math.Abs(samples.Average()), 0f, .001f);
            return samples;
        }

        // High frequencies have more energy in the first difference.
        static float Brightness(float[] clip)
        {
            float energy = 0, difference = 0;
            for (int i = 1; i < clip.Length; i++)
            {
                float step = clip[i] - clip[i - 1];
                difference += step * step;
                energy += clip[i] * clip[i];
            }
            return difference / energy;
        }
    }

    [Fact]
    public void NearbyBurningFuelDrivesTheMixAndMovingAwayClearsIt()
    {
        var grid = new FireGrid(100, 1, 1);
        var cells = new ushort[grid.CellCount];
        cells[1] = Flame(1);
        cells[2] = Flame(7, fuel: 0);
        Array.Fill(cells, Flame(7), 65, 20);
        var field = new FireAmbience();
        field.Reset(cells);
        var weak = field.Listen(grid, 2.5f, .5f, .5f);
        Assert.Equal(1, weak.Nearest);
        var calm = weak.Mix(0);
        Assert.True(calm.Crackle > 0);
        Assert.Equal(0, calm.Roar);
        Assert.Equal(0, calm.Gust);
        var windy = weak.Mix(1);
        Assert.True(windy.Gust > 0);
        Assert.Equal(calm, windy with { Gust = 0 });
        Assert.Equal(default, field.Listen(grid, 33.5f, .5f, .5f).Mix(1));
        var blaze = field.Listen(grid, 73, .5f, .5f);
        Assert.Equal(72, blaze.Nearest);
        Assert.True(blaze.Mix(1).Roar > .6f);
        Assert.True(blaze.Mix(1).Gust > windy.Gust);
    }

    [Fact]
    public void ReloadAndOrderedCellDeltasGiveTheSameSceneUntilSuppressed()
    {
        var grid = new FireGrid(2, 1, 1);
        var field = new FireAmbience();
        field.Reset([Flame(1), 0]);
        var small = Listen();
        field.Observe([new(0, Flame(1), Flame(7)), new(1, 0, Flame(4)), new(1, Flame(4), Flame(7))]);
        var both = Listen();
        Assert.True(both.Mix(0).Roar > 0);
        field.Reset([Flame(7), Flame(7)]);
        Assert.Equal(both, Listen());
        field.Observe([new(1, Flame(7), Flame(7, fuel: 0))]);
        Assert.True(Listen().Mix(0).Crackle > small.Mix(0).Crackle);
        Assert.Equal(0, Listen().Mix(0).Roar);
        field.Observe([new(0, Flame(7), 0)]);
        Assert.Equal(-1, Listen().Nearest);
        Assert.Equal(default, Listen().Mix(1));

        FireScene Listen() => field.Listen(grid, .5f, .5f, .5f);
    }

    [Fact]
    public void PausingHoldsTheFadeAndSuppressionReachesExactSilence()
    {
        var loud = new FireScene(0, 30).Mix(1);
        var quiet = new FireScene(0, 1).Mix(0);
        var fading = loud.Toward(quiet, .05f);
        Assert.True(fading.Roar < loud.Roar && fading.Roar > quiet.Roar);
        Assert.Equal(fading, fading.Toward(default, 0));
        Assert.Equal(loud.Toward(default, .1f), loud.Toward(default, 5));
        for (int i = 0; i < 120; i++) fading = fading.Toward(quiet, 1f / 60);
        Assert.Equal(quiet, fading);
        for (int i = 0; i < 120; i++) fading = fading.Toward(default, 1f / 60);
        Assert.Equal(default, fading);
    }

    private static ushort Flame(int level, int fuel = 8) => PackedCell.Pack(fuel, 15, 3, 0, 0, level);

    [Fact]
    public void SprayFadesAtBothEnds() => CheckOneShot(FireSounds.Spray);

    [Fact]
    public void CoughFadesAtBothEnds() => CheckOneShot(FireSounds.Cough);

    private static void CheckOneShot(Func<float[]> generate)
    {
        var samples = CheckClip(generate);
        Assert.Equal(0f, samples[0]);
        Assert.InRange(Math.Abs(samples[^1]), 0f, .001f);
    }

    private static float[] CheckClip(Func<float[]> generate)
    {
        var samples = generate();
        Assert.Equal(samples, generate());
        Assert.True(samples.All(float.IsFinite));
        Assert.InRange(samples.Max(v => Math.Abs(v)), .05f, .999f);
        Assert.True(samples.Average(v => v * v) > .0001f);
        return samples;
    }
}
