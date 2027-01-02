namespace Wildfire.Core.Tests;

public sealed class PlannedBurnTests
{
    private static readonly ushort Dry = PackedCell.Pack(8, 0, 3, 0, 1, 0);
    private static readonly Guid Pine = Guid.NewGuid();

    [Fact]
    public void KindlingOnlyAddsAWispAndKeepsTheSourceGrade()
    {
        var fuel = WildfireMaterialFieldState.Empty with {
            ContaminationBehavior = WildfireContaminationBehavior.TaintIfSourceContaminated, SoilContamination = 3
        };
        var expected = new FireSimChange(41, SetSmoke: 2, SetSmokeContamination: 3);
        Assert.Equal(expected, PlannedBurn.Kindling(41, default, fuel));
        Assert.Equal(expected with { SetSmokeContamination = 0 }, PlannedBurn.Kindling(41, default, default));
        Assert.Equal(expected with { SetSmokeContamination = 7 },
            PlannedBurn.Kindling(41, default, fuel with { AshQuality = WildfireAshQuality.Tainted }));
        var plume = WildfireTransportFieldState.Empty with { Smoke = 1, SmokeContamination = 5 };
        Assert.Equal(expected with { SetSmokeContamination = 5 }, PlannedBurn.Kindling(41, plume, fuel));
        Assert.Null(PlannedBurn.Kindling(41, plume with { Smoke = 2 }, fuel));
    }

    [Fact]
    public void RootsAreStableAndWetOrHotTreesDoNotRedirectSparks()
    {
        ushort[] field = [Dry, PackedCell.SetWater(Dry, 1), Dry, 0, Dry, Dry, PackedCell.SetHeat(Dry, 1), 0];
        var plan = PlannedBurn.Inspect(new(4, 1, 2), field, default,
            [new(Pine, 0, [4, 0]), new(Guid.NewGuid(), 0, [1, 5]), new(Guid.NewGuid(), 0, [2, 6]), new(Guid.NewGuid(), 0, [3])]);
        Assert.Equal(new BurnSite(Pine, 0), Assert.Single(plan.Sites));
        Assert.Equal((1, 1, 1), (plan.Wet, plan.Hot, plan.Empty));
        Assert.Equal((1, 0, 0), (plan.BorderTiles, plan.DownwindTiles, plan.OverheadTiles));
    }

    [Fact]
    public void DispatchRechecksTheSameEligibilityAfterWaterArrives()
    {
        var grid = new FireGrid(3, 1, 1);
        ushort[] field = [Dry, 0, Dry];
        IgnitionFootprint[] targets = [new(Pine, 0, [0]), new(Guid.NewGuid(), 0, [2])];
        var reviewed = PlannedBurn.Inspect(grid, field, default, targets);
        Assert.Equal(2, reviewed.Sites.Length);
        field[2] = PackedCell.SetWater(Dry, 1);
        var current = PlannedBurn.RecheckSites(grid, field, targets);
        Assert.Equal(new BurnSite(Pine, 0), Assert.Single(current));
        Assert.Equal(PlannedBurn.Inspect(grid, field, default, targets).Sites, current);
    }

    [Fact]
    public void SpentOrUnsettledBaseCannotMoveASparkIntoTheCrown()
    {
        var grid = new FireGrid(1, 1, 4);
        ushort[] field = [Dry, PackedCell.SetFuel(Dry, 0), Dry, Dry];
        IgnitionFootprint spent = new(Pine, 1, [3, 2, 1]);
        IgnitionFootprint missing = new(Guid.NewGuid(), 1, [2, 3]);
        Assert.Null(spent.FirstFueledBase(grid, field));
        Assert.Null(missing.FirstFueledBase(grid, field));
        var review = PlannedBurn.Inspect(grid, field, default, [spent, missing]);
        Assert.Empty(review.Sites);
        Assert.Equal(2, review.Empty);
        field[1] = Dry;
        Assert.Equal(1, spent.FirstFueledBase(grid, field));
    }

    [Fact]
    public void AnotherBaseTileCanStillIgniteButResidualHeatStopsAPlannedBurn()
    {
        var grid = new FireGrid(2, 1, 2);
        ushort[] field = [PackedCell.SetFuel(Dry, 0), Dry, Dry, Dry];
        IgnitionFootprint building = new(Guid.NewGuid(), 0, [2, 3, 1, 0]);
        Assert.Equal(1, building.FirstFueledBase(grid, field));
        field[0] = PackedCell.SetHeat(field[0], 1);
        var review = PlannedBurn.Inspect(grid, field, default, [building]);
        Assert.Empty(review.Sites);
        Assert.Equal(1, review.Hot);
    }

    [Fact]
    public void ExposureUsesExternalFuelAtAllHeightsAndCountsEachTileOnce()
    {
        // West and east neighbours, fuel only at crown height to the south, and a roof.
        ushort[] field = new ushort[36];
        foreach (int i in new[] { 4,5,6,7,16,17,18,19,13,30 }) field[i] = Dry;
        PlannedBurn WithWind(FireSimWind wind) => PlannedBurn.Inspect(new(4, 3, 3), field, wind,
            [new(Pine, 0, [5,17]), new(Guid.NewGuid(), 0, [6,18])]);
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
    public void ReviewChecksOnlyExposedFuel(int hazard, bool expected)
    {
        ushort[] field = new ushort[24];
        foreach (int i in new[] { 0, 2, 8, 13, 16 }) field[i] = Dry;
        var plan = PlannedBurn.Inspect(new(4, 2, 3), field, default, [new(Pine, 0, [0, 8])],
            i => i == hazard ? new(0x0e500c04u, true) { OilTank = true } : new(0x00500c04u, false));
        Assert.Equal(expected, plan.ExplosiveStock);
        Assert.Equal(expected, plan.TaintedFuel);
        Assert.Equal(expected, plan.OilTank);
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
        var plan = PlannedBurn.Inspect(new(4, 2, 1), field, default, [new(Pine, 0, [4]), new(Guid.NewGuid(), 0, [4])]);
        Assert.Single(plan.Sites);
        Assert.Equal(0, plan.BorderTiles);
        Assert.Equal(0, plan.ConnectedTiles);
    }

    [Fact]
    public void ConnectedFuelCrossesCrownsAndStopsAtAGap()
    {
        ushort[] field = [Dry, Dry, 0, Dry, Dry, 0, Dry,  Dry, Dry, Dry, Dry, 0, 0, Dry];
        var plan = PlannedBurn.Inspect(new(7, 1, 2), field, default, [new(Pine, 0, [0, 7])]);
        Assert.Equal(1, plan.BorderTiles);
        Assert.Equal(4, plan.ConnectedTiles);
        Assert.Equal(1, plan.AcrossGapTiles);
        Assert.NotEqual(plan, plan with { AcrossGapTiles = 0 });
        Assert.NotEqual(plan, plan with { ConnectedTiles = 1 });
    }

    [Fact]
    public void NarrowBreakCountsTheFarSideOnceIncludingCrownsAndDiagonals()
    {
        var grid = new FireGrid(6, 5, 2);
        var field = new ushort[grid.CellCount];
        void Plant(int x, int y, int z = 0) => field[grid.ToIndex(x, y, z)] = Dry;
        Plant(0, 0);
        Plant(1, 0);
        Plant(1, 0, 1);
        Plant(3, 0);
        Plant(3, 0, 1); // one column at two heights
        Plant(3, 2, 1); // a diagonal across the break
        Plant(4, 2, 1); // behind that tree
        Plant(5, 0); // must not wrap
        PlannedBurn Inspect() => PlannedBurn.Inspect(grid, field, default, [new(Pine, 0, [0])]);
        var open = Inspect();
        Assert.Equal(1, open.ConnectedTiles);
        Assert.Equal(2, open.AcrossGapTiles);
        Plant(2, 1, 1); // canopy now links both far trees
        var bridged = Inspect();
        Assert.Equal(5, bridged.ConnectedTiles);
        Assert.Equal(1, bridged.AcrossGapTiles); // from (3,0) to (5,0)
    }

    [Fact]
    public void TwoOpenTilesOrASecondSelectedStandDoNotCountAsExposedFuelAcrossTheBreak()
    {
        ushort[] field = [Dry, 0, Dry, 0, 0, Dry];
        var both = PlannedBurn.Inspect(new(6, 1, 1), field, default,
            [new(Pine, 0, [0]), new(Guid.NewGuid(), 0, [2])]);
        Assert.Equal(0, both.AcrossGapTiles);
    }

    [Fact]
    public void MultipleSelectionsShareTheSameBoundedFuelCount()
    {
        var field = Enumerable.Repeat(Dry, 256).ToArray();
        var plan = PlannedBurn.Inspect(new(256, 1, 1), field, default,
            [new(Pine, 0, [0]), new(Guid.NewGuid(), 0, [255])]);
        Assert.Equal(PlannedBurn.ConnectedTileLimit, plan.ConnectedTiles);
        Assert.Null(plan.AcrossGapTiles);
    }

    private static BurnPlant Crop(int cell) => new(cell, BurnPlantKind.Crop);

    [Fact]
    public void WindChangesTheWarningWithoutChangingTheIgnition()
    {
        var grid = new FireGrid(23, 7, 2);
        int root = grid.ToIndex(11, 3, 0);
        int crown = grid.ToIndex(11, 3, 1);
        ushort[] field = new ushort[grid.CellCount];
        field[root] = field[crown] = Dry;
        int east = grid.ToIndex(21, 3, 0);
        int south = grid.ToIndex(11, 1, 0);
        PlannedBurn Check(FireSimWind wind) => PlannedBurn.Inspect(grid, field, wind, [new(Pine, 0, [root, crown])],
            i => new(i == crown ? 0x0e500c04u : 0u, false), [Crop(east), Crop(east), Crop(east + 1), Crop(south), Crop(root - 10), Crop(root + 1),
                new(root - 2, BurnPlantKind.Tree)]);

        var original = Check(new(1, 0, 1));
        var reversed = Check(new(-1, 0, 1));
        Assert.Equal(original.Sites, reversed.Sites);
        Assert.Equal(new BurnExposure(4, 2), original.Plants.Crops);
        Assert.Equal(new BurnExposure(4, 1), reversed.Plants.Crops);
        Assert.Equal(new BurnExposure(4, 0), Check(new(1, 0, 0)).Plants.Crops);
        Assert.Equal(new BurnExposure(1, 0), original.Plants.Trees);
        Assert.Equal(new BurnExposure(1, 1), reversed.Plants.Trees);
        Assert.NotEqual(original, original with { Plants = default });
    }

    [Fact]
    public void ExposedContaminatedNeighborsCountEachCropOnceWithoutWrapping()
    {
        var grid = new FireGrid(40, 3, 1);
        ushort[] field = new ushort[grid.CellCount];
        field[0] = field[1] = field[40] = Dry;
        var plan = PlannedBurn.Inspect(grid, field, new(1, 1, 1), [new(Pine, 0, [0])],
            i => new(i == 0 ? 0u : 0x0e500c04u, false), [Crop(11), Crop(41), Crop(39), Crop(51)]);
        Assert.True(plan.TaintedFuel);
        Assert.False(plan.ExplosiveStock);
        Assert.Equal(new BurnExposure(2, 2), plan.Plants.Crops);
    }

    [Fact]
    public void APlantCanBeDownwindOfTheSecondSourceEvenOnAnotherLevel()
    {
        var grid = new FireGrid(37, 24, 3);
        var field = new ushort[grid.CellCount];
        int west = grid.ToIndex(2, 3, 0);
        int east = grid.ToIndex(18, 15, 0);
        field[west] = field[east] = Dry;
        IgnitionFootprint[] sites = [new(Pine, 0, [west]), new(Guid.NewGuid(), 0, [east])];
        // Both sources are exactly ten tiles away. With wind from the east
        // the first source is downwind of the crop, the second upwind.
        int root = grid.ToIndex(10, 9, 0);
        BurnPlant[] plants = [Crop(root), Crop(root), Crop(grid.ToIndex(10, 9, 2)),
            new(grid.ToIndex(26, 21, 1), BurnPlantKind.Tree), Crop(grid.ToIndex(26, 22, 0))];
        var plan = PlannedBurn.Inspect(grid, field, new(-1, 0, 1), sites, _ => new(0, false, true), plants);
        Assert.Equal(new BurnExposure(2, 2), plan.Plants.Crops);
        Assert.Equal(new BurnExposure(1, 0), plan.Plants.Trees);
    }

    [Fact]
    public void ALocalPollutionWarningDoesNotStoreEveryDistantPlant()
    {
        var grid = new FireGrid(128, 128, 1);
        var field = new ushort[grid.CellCount];
        field[0] = Dry;
        BurnPlant[] plants = Enumerable.Range(64 * grid.Width, 8192).Select(Crop).ToArray();
        PlannedBurn Review() => PlannedBurn.Inspect(grid, field, default,
            [new(Pine, 0, [0])], _ => new(0, false, true), plants);

        Assert.True(Review().TaintedFuel);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var plan = Review();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(default, plan.Plants);
        Assert.True(bytes < plants.Length * sizeof(int), $"Allocated {bytes} bytes");
    }

    [Fact]
    public void ContaminatedStockCanPolluteACleanSiteAndInvalidateAnEarlierReview()
    {
        PlannedBurn Inspect(bool stocked) => PlannedBurn.Inspect(new(3, 1, 1), [Dry, Dry, 0], new(1, 0, 1),
            [new(Pine, 0, [0])], i => new(0x00500f05, false, i == 1 && stocked), [Crop(2)]);
        var before = Inspect(false);
        var after = Inspect(true);
        Assert.False(before.TaintedFuel);
        Assert.True(after.TaintedFuel);
        Assert.Equal(new BurnExposure(1, 1), after.Plants.Crops);
        Assert.NotEqual(before, after with { Sites = before.Sites });
    }

    [Fact]
    public void CleanOrRejectedSelectionsSkipTheNativeCropScan()
    {
        ushort[] field = [Dry, PackedCell.SetWater(Dry, 1)];
        foreach (int selected in new[] { 0, 1 })
        {
            var plan = PlannedBurn.Inspect(new(2, 1, 1), field, default, [new(Pine, 0, [selected])],
                _ => new(0u, true), Enumerable.Range(0, 1).Select<int, BurnPlant>(_ => throw new InvalidOperationException()));
            Assert.Equal(selected == 0, plan.ExplosiveStock);
            Assert.False(plan.TaintedFuel);
            Assert.Equal(default, plan.Plants.Crops);
        }
    }
}
