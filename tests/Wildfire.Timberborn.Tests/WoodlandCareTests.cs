using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class WoodlandCareTests
{
    [Fact]
    public void CoverageSwitchesKeepProgressButLosingTheLastCrewRequiresFreshWork()
    {
        float time = 1;
        var day = Proxy("TimeSystem.IDayNightCycle", m => m.Name == "get_HoursPassedToday" ? time : null);
        var events = New("SingletonSystem.EventBus");
        var hours = New("WorkSystem.WorkingHoursManager", null, day, events);
        hours.GetType().GetProperty("WorkedPartOfDay")!.SetValue(hours, .5f);
        var care = Activator.CreateInstance(Mod("Woodland.WoodlandCare"), null, events, day, hours)!;
        Set(care, "<RequiredSteps>k__BackingField", 2);
        var plant = Activator.CreateInstance(Mod("Woodland.WoodlandPlant"), care)!;
        void Assign(string crew) => Call(care, "Assign", plant, Enum.Parse(Mod("Woodland.TendedBy"), crew));
        void Step() => Call(care, "Complete", new object[] { null! });

        Assign("Forester");
        Assign("Lumberjack");
        Step();
        Assert.Equal(1, Get(plant, "WorkSteps"));
        time = 19;
        Step();
        Assert.Equal(false, Get(plant, "Managed"));
        time = 2;
        Assign("Forester");
        Step();
        Assert.Equal(true, Get(plant, "Managed"));
        Step();
        Assert.Equal(2, Get(plant, "WorkSteps"));
        Assign("None");
        Assign("Forester");
        Assert.Equal(0, Get(plant, "WorkSteps"));
        Assert.Equal(false, Get(plant, "Managed"));
    }
}
