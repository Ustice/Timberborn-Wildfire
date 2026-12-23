using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Theory]
    [InlineData("building", 9)]
    [InlineData("tunnel", 14)]
    public void FuelSpendWaitsForNativeWorkThenPrecedesRepeatedIgnition(string selector, byte remaining)
    {
        var simulator = new RecordingFireSimulator(4, 3, 1);
        using var fire = CreateInitializedFireSystem(simulator);
        FireSimChange ignition = new(0, SetHeat: 15);
        fire.RegisterSustainedIgnitionChanges([ignition], "burn_tool");
        fire.Tick();

        var building = CreateBurnDamageState("structure:mill", "LumberMill", TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12, flammability: 2, damageCapacity: 30, damageTaken: 0, ownedCellIndices: [4]);
        fire.Qa.QueueQaDeltaStimulus(selector, new[] { building }.ToDictionary(s => s.TargetKey),
            tunnelFireTargetApi: new TunnelSearch());
        fire.Tick();
        var prime = Assert.Single(simulator.RegisteredChanges.Skip(1));
        Assert.Equal(4, prime.CellIndex);

        FireSimChange water = new(2, SetWater: 3);
        fire.PrepareNativeInputs = () => fire.RegisterChange(water);
        fire.Tick();
        fire.PrepareNativeInputs = null;
        Assert.Equal(water, Assert.Single(simulator.RegisteredChanges.Skip(2)));

        simulator.FailNextTick = true;
        Assert.Throws<InvalidOperationException>(() => fire.Tick());
        var spend = prime with { SetFuel = remaining };
        Assert.Equal(spend, Assert.Single(simulator.RegisteredChanges.Skip(3)));

        fire.Tick(); // Retry the same input without queuing another decrease.
        fire.Tick();
        Assert.Equal([ignition, prime, water, spend, ignition], simulator.RegisteredChanges);
    }

    [Fact]
    public void ReinitializationDiscardsTheSecondHalfOfADamageProbe()
    {
        var simulator = new RecordingFireSimulator(4, 3, 1);
        using var fire = CreateInitializedFireSystem(simulator);
        fire.Qa.QueueQaDeltaStimulus("tunnel", tunnelFireTargetApi: new TunnelSearch());
        fire.Tick();
        Assert.Single(simulator.RegisteredChanges);

        fire.Initialize(new FireGrid(4, 3, 1), []);
        simulator.RegisteredChanges.Clear();
        fire.Tick();
        Assert.Empty(simulator.RegisteredChanges);
    }
}
