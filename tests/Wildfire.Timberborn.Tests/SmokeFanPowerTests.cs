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
        var blocker = New("BlockingSystem.BlockableObject");
        Set(node, "_blockableObject", blocker);

        var fan = Activator.CreateInstance(Mod("Fan.SmokeFan"), new object?[] { null })!;
        Set(fan, "_node", node);
        Set(fan, "_finished", true);
        Set(actuals, "<PowerInput>k__BackingField", input);
        Set(graph, "<PowerDemand>k__BackingField", load + input);
        Assert.Equal(0, Get(fan, "Power"));
        Set(graph, "<PowerSupply>k__BackingField", supply);
        Assert.Equal(545, Get(fan, "Power"));
        Set(graph, "<PowerSupply>k__BackingField", supply / 2);
        Assert.Equal(273, Get(fan, "Power"));
        Set(graph, "<PowerSupply>k__BackingField", supply + 15);
        Assert.Equal(573, Get(fan, "Power"));
        Set(graph, "<PowerDemand>k__BackingField", input);
        Assert.Equal(1000, Get(fan, "Power"));
        // The native pause switch blocks the consumer. Keep the shaft and
        // demand live to catch a fan that responds only to network efficiency.
        var pause = New("Buildings.PausableBuilding", (object?)null);
        Call(blocker, "Block", pause);
        Assert.Equal(0, Get(fan, "Power"));
        Call(blocker, "Unblock", pause);
        Assert.Equal(1000, Get(fan, "Power"));
        Set(actuals, "<PowerInput>k__BackingField", 0);
        Assert.Equal(0, Get(fan, "Power"));
    }
}
