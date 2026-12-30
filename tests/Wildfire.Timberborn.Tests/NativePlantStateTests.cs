using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativePlantStateTests
{
    [Fact]
    public void StagedCropTracksCurrentDeathGrowthAndDeclarationAcrossRebuilds()
    {
        var cache = new PlantObservationCache();
        var roles = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var crop = new TimberbornInitialMaterialBody(roles.EntityId, "Carrot", TimberbornInitialBodyShape.Crop,
            [new(new(0, 0, 0), 0)],
            [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Carrot", 2, "Carrot", 2, false, true)], [], null);
        var first = cache.ObserveStanding(crop, roles, null, false);
        Assert.NotNull(first);
        Assert.True(first.SupportsRetainedFieldPlantMaterial);
        Assert.False(first.SupportsRetainedTreeMaterial);
        Assert.Null(first.InitialGrowthProgress);
        Assert.False(first.IsDead);
        Assert.Same(first, cache.ObserveStanding(crop, roles, null, false));

        var growing = cache.ObserveStanding(crop, roles, .25f, false);
        Assert.NotNull(growing);
        Assert.Equal(.25f, growing.InitialGrowthProgress);
        var dead = cache.ObserveStanding(crop, roles, .25f, true);
        Assert.NotNull(dead);
        Assert.True(dead.IsDead);
        Assert.False(growing.IsDead);
        Assert.False(dead.SupportsHarvestedTreeStock);
        Assert.False(dead.SupportsEmptyTreeRemnant);

        var rebuilt = new TimberbornBodyInventoryDeclarations(roles.EntityId, []);
        var next = cache.ObserveStanding(crop, rebuilt, .25f, true);
        Assert.NotNull(next);
        Assert.Same(rebuilt.Declarations, next.Inventories);
        Assert.True(dead.SameReadings(next));

        cache.Observe(new(null, true, false, .25f, false, false, false), rebuilt);
        Assert.True(cache.ObserveStanding(crop, rebuilt, .25f, true)!.SupportsRetainedFieldPlantMaterial);
    }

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
