using UnityEngine;

namespace Wildfire.Timberborn.Tests;

public sealed class FireEffectTuningTests
{
    [Fact]
    public void SmokeUsesTwoColorsAndStartsAboveTheFlame()
    {
        var floats = new Dictionary<string, float>();
        var colors = new Dictionary<string, Color>();
        FireEffectTuning.BindSmoke(1f, floats.Add, colors.Add);

        Assert.Equal(new Color(.34f, .35f, .34f), colors["_BaseColor"]);
        Assert.Equal(new Color(.35f, .05f, .10f), colors["_ContamColor"]);
        Assert.Equal(0f, floats["_IsSteam"]);
        Assert.Equal(1.38f, floats["_Radius"]);
        Assert.Equal(3.55f, floats["_HeightOffset"]);
        Assert.Equal(.74f, floats["_MaxOpacity"]);
        Assert.Equal(8f, floats["_PuffsPerCell"]);
        Assert.Equal(FireEffectTuning.CloudVerticesPerCell, 6 * floats["_PuffsPerCell"]);
    }

    [Fact]
    public void CleanSteamStartsNearTheGroundAndStopsBelowSmoke()
    {
        var floats = new Dictionary<string, float>();
        var colors = new Dictionary<string, Color>();
        FireEffectTuning.BindSteam(1f, floats.Add, colors.Add);

        Assert.Equal(new Color(.92f, .98f, 1f), colors["_BaseColor"]);
        Assert.DoesNotContain("_ContamColor", colors.Keys);
        Assert.Equal(1f, floats["_IsSteam"]);
        Assert.Equal(1.18f, floats["_Radius"]);
        Assert.Equal(.08f, floats["_HeightOffset"]);
        Assert.Equal(2.85f, floats["_MaxSteamHeight"]);
        Assert.Equal(.72f, floats["_MaxOpacity"]);
        Assert.Equal(8f, floats["_PuffsPerCell"]);
        Assert.Equal(FireEffectTuning.CloudVerticesPerCell, 6 * floats["_PuffsPerCell"]);
    }

    [Fact]
    public void SmoothingPreservesDistinctRiseAndDecayRates()
    {
        var rates = new Dictionary<string, float>();
        FireEffectTuning.BindSmoothing(rates.Add);
        Assert.Equal(4f, rates["_FireUpSpeed"]);
        Assert.Equal(2f, rates["_FireDownSpeed"]);
        Assert.Equal(2.8f, rates["_SmokeUpSpeed"]);
        Assert.Equal(.72f, rates["_SmokeDownSpeed"]);
        Assert.Equal(3.1f, rates["_SteamUpSpeed"]);
        Assert.Equal(.7f, rates["_SteamDownSpeed"]);
        Assert.Equal(.7f, FireEffectTuning.SlowestDecay);
    }

    [Theory]
    [InlineData(.5f, .37f, .36f)]
    [InlineData(2f, 1f, 1f)]
    public void InitialOpacityMatchesChangingIntensityDuringPlay(float scale, float smoke, float steam)
    {
        var initial = new Dictionary<string, float>();
        FireEffectTuning.BindSmoke(scale, initial.Add, (_, _) => { });
        Assert.Equal(smoke, initial["_MaxOpacity"]);
        Assert.Equal(smoke, FireEffectTuning.SmokeOpacity(scale));
        initial.Clear();
        FireEffectTuning.BindSteam(scale, initial.Add, (_, _) => { });
        Assert.Equal(steam, initial["_MaxOpacity"]);
        Assert.Equal(steam, FireEffectTuning.SteamOpacity(scale));
    }
}
