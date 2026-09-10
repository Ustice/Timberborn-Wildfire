using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TreeMortalityTests
{
    [Fact]
    public void PineSurvivesPartialBurnAndDiesAtItsBlueprintThreshold()
    {
        var fixture = new Fixture(TimberbornBurnableCatalog.Default.Lookup("Pine"));
        Assert.Equal(6, fixture.Profile.DestructionThreshold);
        Assert.Equal(8, fixture.Profile.FuelValue);

        fixture.Step(75, 8, 4);
        Assert.DoesNotContain(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        fixture.Step(76, 4, 3);
        Assert.DoesNotContain(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        fixture.Step(77, 3, 2);
        var death = Assert.Single(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        Assert.Equal(6, death.DamageTaken);
        Assert.Equal(24, death.DamageCapacity); // Mortality is independent of the two Logs' accounting value.
    }

    [Fact]
    public void RestoredPartialDamageKeepsTheSameDeathThreshold()
    {
        var original = new Fixture(TimberbornBurnableCatalog.Default.Lookup("Pine"));
        original.Step(75, 8, 4);
        var restored = new Fixture(original.Profile);
        restored.Damage.RestoreState(original.Damage.States.Values.Select(state => state.ToSnapshot()));
        restored.Step(76, 4, 3);
        Assert.DoesNotContain(restored.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        restored.Step(77, 3, 2);
        Assert.Single(restored.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
    }

    [Fact]
    public void DepletionStillKillsEvenWhenDamageThresholdExceedsAvailableFuel()
    {
        var fixture = new Fixture(TimberbornBurnableCatalog.Default.Lookup("Pine") with { DestructionThreshold = 20 });
        fixture.Step(75, 8, 0);
        Assert.Single(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        Assert.Single(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover);
    }

    private sealed class Fixture
    {
        internal readonly TimberbornBurnableProfile Profile;
        internal readonly TimberbornBurnDamageService Damage;
        internal readonly RecordingNative Native = new();
        private readonly TimberbornTreeBurnConsequenceSink _trees;
        internal Fixture(TimberbornBurnableProfile profile)
        {
            Profile = profile;
            var descriptor = new TimberbornBurnDamageDescriptor("Pine", TimberbornBurnDamageTargetKind.Tree,
                TimberbornBurnMaterialKind.Wood, resourceYields: [new("Log", 2)], burnableProfile: profile);
            Damage = new(new TimberbornBurnDamageDescriptorCatalog([descriptor]));
            Damage.RegisterTargets(new FireGrid(1, 1, 1), [new(new("pine"), "Pine", [new(0, 0, 0)])]);
            _trees = new(Damage, Native);
        }
        internal void Step(uint tick, int oldFuel, int newFuel)
        {
            var decision = TimberbornFireCellDeltaDecision.FromDelta(new CellDelta(0,
                PackedCell.Pack(oldFuel, 10, 3, 0, 1, 4), PackedCell.Pack(newFuel, 10, 3, 0, 1, 4)));
            Damage.ApplyDamage(tick, [decision]);
            _trees.ApplyConsequences(tick, [decision]);
        }
    }

    private sealed class RecordingNative : ITimberbornTreeBurnConsequenceApi
    {
        internal readonly List<TimberbornTreeBurnConsequence> Calls = [];
        public TimberbornTreeBurnConsequenceResult ApplyConsequence(TimberbornTreeBurnConsequence consequence)
        {
            Calls.Add(consequence);
            return new(TimberbornTreeBurnConsequenceStatus.Applied,
                consequence.Kind == TimberbornTreeBurnConsequenceKind.ReduceYield ? consequence.YieldLost : 0);
        }
    }
}
