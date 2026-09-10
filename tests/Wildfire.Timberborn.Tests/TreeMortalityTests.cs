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

    [Theory]
    [InlineData(8)] // Upper-cell water evaporation after the trunk became a stump (live tick 89).
    [InlineData(0)] // A later upper-cell depletion cannot mutate the completed stump again either.
    public void BurnedLeftoverPresentationRemainsTerminalWhenAnotherTreeCellChanges(int upperFuel)
    {
        var fixture = new Fixture(TimberbornBurnableCatalog.Default.Lookup("Pine"));
        fixture.Step(75, 8, 4);
        fixture.Step(81, 4, 0);
        Assert.Single(fixture.Native.Calls, call => call.Kind == TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover);
        fixture.Native.Calls.Clear();

        fixture.Step(89, 8, upperFuel, cell: 1, oldWater: 3, newWater: 2);

        Assert.DoesNotContain(fixture.Native.Calls, call => call.Kind is
            TimberbornTreeBurnConsequenceKind.MarkBurnedVisual or
            TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover or TimberbornTreeBurnConsequenceKind.KillTree);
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
            Damage.RegisterTargets(new FireGrid(1, 1, 2), [new(new("pine"), "Pine", [new(0, 0, 0), new(0, 0, 1)])]);
            _trees = new(Damage, Native);
        }
        internal void Step(uint tick, int oldFuel, int newFuel, int cell = 0, int oldWater = 0, int newWater = 0)
        {
            var decision = TimberbornFireCellDeltaDecision.FromDelta(new CellDelta(cell,
                PackedCell.Pack(oldFuel, 10, 3, oldWater, 1, 4), PackedCell.Pack(newFuel, 10, 3, newWater, 1, 4)));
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
