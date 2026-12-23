using System.Runtime.CompilerServices;
using Wildfire.Core;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeIgnitionWeatherTests
{
    [Fact]
    public void ReplacementDroughtGetsTheSameSeededOpportunityAsNativeDrought()
    {
        var native = Blank("HazardousWeatherSystem.DroughtWeather");
        Assert.Equal("DroughtWeather", Get(native, "Id"));
        var replacement = Stage("DroughtWeather");
        Assert.False(native.GetType().IsInstanceOfType(replacement));
        Assert.True(Active(native));
        Assert.True(Active(replacement));

        var dry = new NaturalIgnitionCandidate(3, NaturalIgnitionKind.DeadVegetation,
            PackedCell.Pack(4, 0, 1, 0, 1, 0), 0, true);
        NaturalIgnitionCandidate[] candidates = [dry, dry with { CellIndex = 4, SoilMoisture = 16 },
            dry with { CellIndex = 5, Cell = PackedCell.SetWater(dry.Cell, 1) }];
        NaturalIgnitionDecision Evaluate(object stage) =>
            NaturalIgnition.Evaluate(candidates, 480, 8, Active(stage), NaturalIgnitionParameters.Default);

        var decision = Evaluate(replacement);
        Assert.Equal(Evaluate(native), decision);
        Assert.Equal(4u, decision.Chance);
        Assert.Equal(2u, decision.Roll);
        Assert.Equal(3, decision.CellIndex);
        Assert.Equal(2, decision.Wet);
    }

    [Fact]
    public void TemperateDaysDoNotConsultTheUpcomingHazard()
    {
        var upcoming = Proxy("HazardousWeatherSystem.IHazardousWeather",
            _ => throw new InvalidOperationException("Upcoming drought is not active."));
        Assert.False(Active(upcoming, day: 5));
    }

    [Fact]
    public void MissingAndBadtideStagesRemainOrdinary()
    {
        Assert.False(Active(null));
        Assert.False(Active(Blank("HazardousWeatherSystem.BadtideWeather")));
    }

    [Theory]
    [InlineData("Drought")]
    [InlineData("Skyblight")]
    [InlineData("droughtweather")]
    [InlineData("CustomDroughtWeather")]
    public void OtherIdsDoNotGetTheDroughtMultiplier(string id) => Assert.False(Active(Stage(id)));

    private static object Stage(string id) => Proxy("HazardousWeatherSystem.IHazardousWeather", method =>
    {
        Assert.Equal("get_Id", method.Name);
        return id;
    });

    private static object Blank(string type) => RuntimeHelpers.GetUninitializedObject(T(type));

    private static bool Active(object? stage, int day = 6)
    {
        var cycle = Blank("GameCycleSystem.GameCycleService");
        Set(cycle, "<CycleDay>k__BackingField", day);
        var weather = Blank("WeatherSystem.WeatherService");
        Set(weather, "_gameCycleService", cycle);
        var temperate = Blank("WeatherSystem.TemperateWeatherDurationService");
        Set(temperate, "<TemperateWeatherDuration>k__BackingField", 5);
        Set(weather, "_temperateWeatherDurationService", temperate);
        var hazard = Blank("HazardousWeatherSystem.HazardousWeatherService");
        if (stage != null) Set(hazard, "<CurrentCycleHazardousWeather>k__BackingField", stage);
        var observer = Activator.CreateInstance(Mod("Ignition.TimberbornNaturalIgnition"),
            null, null, null, null, null, weather, hazard, null)!;
        return (bool)Get(observer, "IsActiveDrought");
    }
}
