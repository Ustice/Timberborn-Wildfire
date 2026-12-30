using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class InitialSimulationAssemblyTests
{
    private static readonly TimberbornInitialOwnedPlan Plan = new([], FireSimParameters.Default, 123);

    [Fact]
    public void FormationMatchesCellResolutionIncludingWetOwnersAndExposedBaselines()
    {
        var grid = new FireGrid(4, 1, 4);
        var environment = TimberbornInitialEnvironmentProjection.Project(new(grid, [0, 1],
            [new(4, 4, .3f, true, true), new(5, 8, .7f, true, true)],
            [new(0, 0, 1, 4, 2.5f, 0, 0), new(1, 0, 1, 4, 2, .8f, 0)]));
        var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
        registry.Reconcile([
            new(Guid.NewGuid(), [new(new(0, 0, 0), 4), new(new(0, 0, 1), 8)], [TimberbornMaterialPart.Tree("Pine")]),
            new(Guid.NewGuid(), [new(new(0, 0, 0), 8)], [TimberbornMaterialPart.Building("LumberMill.Folktails")]),
            new(Guid.NewGuid(), [new(new(0, 0, 0), 9)], [TimberbornMaterialPart.RecoveredStock()])
        ], []);
        Assert.Null(registry.DesiredCells[9].Owner);
        var resolved = Enumerable.Range(0, grid.CellCount).Select(registry.ResolveCell).ToArray();
        var expected = environment.OverlayInitialFields(grid,
            resolved.Select(r => r.PackedDefinition).ToArray(),
            resolved.Select(r => WildfireMaterialFieldState.FromMaterialProfile(r.Profile).Pack()).ToArray());

        var field = TimberbornInitialSimulationAssembly.Build(registry, environment, Plan);
        Assert.Equal(expected.Cells, field.Cells);
        Assert.Equal(expected.CompanionFields, field.CompanionFields);
        Assert.Equal(resolved.Select(r => r.Owner?.TargetId ?? 0), field.TargetIds);
        Assert.Equal(resolved.Select(r => r.Owner?.SlotId ?? 0), field.SlotIds);
        var visible = resolved.Where(r => r.Owner.HasValue).Select(r => r.Owner!.Value)
            .Select(owner => new FireSimMaterialIdentity(owner.TargetId, owner.SlotId));
        Assert.Equal(visible.OrderBy(id => id.TargetId).ThenBy(id => id.SlotId), field.MaterialAuthority.KnownSlots);
        Assert.Equal(Plan.Seed, field.Seed);
    }

    [Fact]
    public void UnoccupiedWorldOnlyAllocatesTheFivePlanesAndTheirValidatedCopiesAtMapScale()
    {
        var grid = new FireGrid(64, 64, 4);
        var environment = TimberbornInitialEnvironmentProjection.Project(new(grid, [], [], []));
        var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
        TimberbornInitialSimulationAssembly.Build(registry, environment, Plan);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var field = TimberbornInitialSimulationAssembly.Build(registry, environment, Plan);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        const int bytesPerCell = sizeof(ushort) + 4 * sizeof(uint);
        Assert.True(bytes < grid.CellCount * 2L * bytesPerCell + 32768, $"Formation allocated {bytes} bytes");
        Assert.Empty(field.MaterialAuthority.KnownSlots);
    }
}
