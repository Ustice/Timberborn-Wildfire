namespace Wildfire.Core.Tests;

public sealed class PathScorchTests
{
    [Fact]
    public void PavingOverAnOldBurnKeepsItsShouldersAndReheatingCharsEvenSaturatedSoil()
    {
        var grid = new FireGrid(2, 1, 1);
        var old = Guid.NewGuid();
        var replacement = Guid.NewGuid();
        var scorch = new GroundScorch();
        scorch.BindPaths(grid, _ => true, [(0, old)], null);
        ushort heat = PackedCell.SetHeat(0, 15);
        for (int i = 0; i < 6; i++) scorch.Advance([new(0, 0, heat)], [heat, 0], 1, _ => true);
        scorch.Advance([], [0, 0], 1, _ => true);
        var marks = scorch.Cells;
        Assert.Equal(6, Assert.Single(marks).Level);
        Assert.True(Assert.Single(scorch.PathPatches).AbovePath);
        scorch.SetPath(0, old, true);
        Assert.Same(marks, scorch.Cells);

        scorch.SetPath(0, old, false);
        Assert.Equal(marks, scorch.Cells);
        Assert.Empty(scorch.PathPatches);
        scorch.SetPath(0, replacement, true);
        scorch.SetPath(0, old, false);
        Assert.Equal(marks, scorch.Cells);
        Assert.False(Assert.Single(scorch.PathPatches).AbovePath);
        var loaded = new GroundScorch();
        Assert.True(loaded.Restore(scorch.Encode()!, grid.CellCount));
        loaded.BindPaths(grid, _ => true, [(0, replacement)], scorch.EncodePaths());
        Assert.Equal(marks, loaded.Cells);
        Assert.False(Assert.Single(loaded.PathPatches).AbovePath);
        loaded.Advance([new(0, 0, heat)], [heat, 0], 1, _ => true);
        Assert.Equal(marks, loaded.Cells);
        Assert.True(Assert.Single(loaded.PathPatches).AbovePath);
        Assert.Null(loaded.EncodePaths());
    }

    [Fact]
    public void SoftFringeIsClippedToGroundPathsWithoutWrappingOrTouchingBridges()
    {
        var grid = new FireGrid(4, 3, 2);
        var scorch = new GroundScorch();
        scorch.BindPaths(grid, i => i != 4, [(1, Guid.NewGuid()), (3, Guid.NewGuid()),
            (4, Guid.NewGuid()), (12, Guid.NewGuid())], null);
        scorch.Record(Guid.NewGuid(), 0);
        var field = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 4, 3, 2)
            { ScorchedSoil = scorch.Cells, PathPatches = scorch.PathPatches };
        Assert.Equal(new PathPatch(1, new(0, 2), false), Assert.Single(field.PathPatches));
        var mesh = AshOverlayGeometry.Build(field, .02f, debug: false);
        Assert.Equal(mesh.Triangles.Length, mesh.PathStart);
        Assert.Equal((1f, 0f), (mesh.Vertices[4].x, mesh.Vertices[4].z));
        Assert.Equal((1.625f, 1f), (mesh.Vertices[7].x, mesh.Vertices[7].z));
        Assert.Equal(1.625f / 2.25f, mesh.Colors[4].r);
        Assert.Equal(1f, mesh.Colors[7].r);
        Assert.Equal(3f, mesh.Layers[4].x);
    }
}
