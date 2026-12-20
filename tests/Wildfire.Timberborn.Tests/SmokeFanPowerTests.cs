using System.IO.Compression;
using System.Text.Json;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class SmokeFanPowerTests
{
    // Supply the network totals from the blueprints. Let Timberborn's graph
    // calculate efficiency and the actual SmokeFan convert it into work.
    [Fact]
    public void SharingAWheelWithTheNumbercruncherLeavesFractionalPower()
    {
        using var blueprints = ZipFile.OpenRead(Path.Combine(Native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        int Rating(string name, string property)
        {
            using var stream = blueprints.Entries.Single(e => e.FullName.EndsWith($"/{name}.IronTeeth.blueprint.json", StringComparison.Ordinal)).Open();
            using var json = JsonDocument.Parse(stream);
            return json.RootElement.GetProperty("MechanicalNodeSpec").GetProperty(property).GetInt32();
        }

        int supply = Rating("LargePowerWheel", "PowerOutput");
        int load = Rating("Numbercruncher", "PowerInput");
        using var fanBlueprint = FireResponseBlueprint.Open("SmokeFan.IronTeeth");
        int input = fanBlueprint.RootElement.GetProperty("MechanicalNodeSpec").GetProperty("PowerInput").GetInt32();
        var clock = Proxy("TimeSystem.IDayNightCycle", m => m.Name == "get_FixedDeltaTimeInHours"
            ? .01f : throw new InvalidOperationException(m.Name));
        var graph = New("MechanicalSystem.MechanicalGraph", null, null, clock);
        var node = New("MechanicalSystem.MechanicalNode", null, null);
        var actuals = New("MechanicalSystem.MechanicalNodeActuals");
        Set(node, "<Actuals>k__BackingField", actuals);
        Set(node, "<Graph>k__BackingField", graph);
        Set(node, "_blockableObject", New("BlockingSystem.BlockableObject"));

        var fan = Activator.CreateInstance(Mod("Fan.SmokeFan"), new object?[] { null })!;
        Set(fan, "_node", node);
        Set(fan, "_finished", true);
        Set(actuals, "<PowerInput>k__BackingField", input);
        Set(graph, "<PowerDemand>k__BackingField", load + input);
        Assert.Equal(0, Get(fan, "Power"));
        Set(graph, "<PowerSupply>k__BackingField", supply);
        Assert.Equal(545, Get(fan, "Power"));
        Set(graph, "<PowerDemand>k__BackingField", input);
        Assert.Equal(1000, Get(fan, "Power"));
        Set(actuals, "<PowerInput>k__BackingField", 0);
        Assert.Equal(0, Get(fan, "Power"));
    }
}
