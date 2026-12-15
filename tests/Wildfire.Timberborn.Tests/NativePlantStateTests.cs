using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativePlantStateTests
{
    [Fact]
    public void OnlyIdenticalReadingsOfTheSameDeclarationShareAnObservation()
    {
        var declarations = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var state = new NativePlantState(null, false, true, 0.5f, false, false, false);
        var original = state.Observe(declarations, null);
        Assert.Same(original, state.Observe(declarations, original));
        var replacement = new TimberbornBodyInventoryDeclarations(declarations.EntityId, []);
        Assert.Same(replacement.Declarations, state.Observe(replacement, original).Inventories);

        NativePlantState[] changes =
        [
            state with { Exclusion = TimberbornInitialCaptureExclusion.TreeLeftover },
            state with { IsDead = true }, state with { IsDead = null },
            state with { Tree = false }, state with { Growth = 0.51f }, state with { Growth = null },
            state with { FieldPlant = true }, state with { Empty = true }, state with { Harvested = true }
        ];
        foreach (var change in changes)
        {
            var current = change.Observe(declarations, original);
            Assert.NotSame(original, current);
            Assert.True(current.SameReadings(change.Observe(declarations, null)));
            Assert.False(original.SameReadings(current));
        }
        Assert.Throws<ArgumentException>(() => (state with { Growth = float.NaN }).Observe(declarations, original));
        Assert.Equal(0.5f, original.InitialGrowthProgress);
    }
}
