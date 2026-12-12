namespace Wildfire.Core.Tests;

public sealed class PlannedBurnTests
{
    private static readonly ushort Dry = PackedCell.Pack(8, 0, 3, 0, 1, 0);
    private static readonly Guid Pine = Guid.NewGuid();

    [Fact]
    public void RootsAreStableAndWetOrHotTreesDoNotRedirectSparks()
    {
        ushort[] field = [Dry, PackedCell.SetWater(Dry, 1), Dry, 0, Dry, Dry, PackedCell.SetHeat(Dry, 1), 0];
        var plan = PlannedBurn.Inspect(new(4, 1, 2), field, default,
            [(Pine, [4, 0]), (Guid.NewGuid(), [1, 5]), (Guid.NewGuid(), [2, 6]), (Guid.NewGuid(), [3])]);
        Assert.Equal(new BurnSite(Pine, 0), Assert.Single(plan.Sites));
        Assert.Equal((1, 1, 1), (plan.Wet, plan.Hot, plan.Empty));
        Assert.Equal((1, 0, 0), (plan.BorderTiles, plan.DownwindTiles, plan.OverheadTiles));
    }

    [Fact]
    public void ExposureUsesExternalFuelAtAllHeightsAndCountsEachTileOnce()
    {
        // West and east neighbours, fuel only at crown height to the south, and a roof.
        ushort[] field = new ushort[36];
        foreach (int i in new[] { 4,5,6,7,16,17,18,19,13,30 }) field[i] = Dry;
        PlannedBurn WithWind(FireSimWind wind) => PlannedBurn.Inspect(new(4, 3, 3), field, wind,
            [(Pine, [5,17]), (Guid.NewGuid(), [6,18])]);
        var south = WithWind(new(0, -2, 1));
        Assert.Equal(2, south.Sites.Length);
        Assert.Equal((3, 1, 1), (south.BorderTiles, south.DownwindTiles, south.OverheadTiles));
        Assert.Equal(0, WithWind(new(0, 2, 1)).DownwindTiles);
        Assert.Equal(0, WithWind(new(1, 1, 0)).DownwindTiles);
    }

    [Theory]
    [InlineData(0, true)]  // selected root
    [InlineData(8, true)]  // selected crown
    [InlineData(13, true)] // diagonal at crown height
    [InlineData(16, true)] // directly overhead
    [InlineData(1, false)] // empty
    [InlineData(2, false)] // beyond the perimeter
    public void ReviewChecksOnlyExposedFuel(int contaminated, bool expected)
    {
        ushort[] field = new ushort[24];
        foreach (int i in new[] { 0, 2, 8, 13, 16 }) field[i] = Dry;
        var plan = PlannedBurn.Inspect(new(4, 2, 3), field, default, [(Pine, [0, 8])],
            i => i == contaminated ? 0x0e500c04u : 0x00500c04u);
        Assert.Equal(expected, plan.TaintedFuel);
    }

    [Fact]
    public void ConditionalSourcesNeedSoilContaminationButTaintedFuelAndAshDoNot()
    {
        var clean = WildfireMaterialFieldState.Unpack(0x00500c04);
        Assert.False(clean.EmitsTaintedSmoke);
        Assert.True((clean with { SoilContamination = 1 }).EmitsTaintedSmoke);
        Assert.True((clean with { AshQuality = WildfireAshQuality.Tainted }).EmitsTaintedSmoke);
        Assert.True((clean with { ContaminationBehavior = WildfireContaminationBehavior.TaintedSource }).EmitsTaintedSmoke);
        Assert.True(WildfireMaterialFieldState.Unknown.EmitsTaintedSmoke);
        Assert.False((WildfireMaterialFieldState.Empty with { SoilContamination = 7 }).EmitsTaintedSmoke);
    }

    [Fact]
    public void EdgesDoNotWrapAndSharedBasesReceiveOnlyOneSpark()
    {
        ushort[] field = [0, 0, 0, Dry, Dry, 0, 0, 0];
        var plan = PlannedBurn.Inspect(new(4, 2, 1), field, default, [(Pine, [4]), (Guid.NewGuid(), [4])]);
        Assert.Single(plan.Sites);
        Assert.Equal(0, plan.BorderTiles);
    }
}
