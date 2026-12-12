namespace Wildfire.Core.Tests;

public sealed class CanopyHeatTests
{
    [Fact]
    public void ExchangeIsBounded()
    {
        Assert.InRange(CanopyHeat.Uptake, 0f, 1f);
        Assert.Equal(.03, CanopyHeat.Uptake*2, 6);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, .5)]
    [InlineData(-1, .5)]
    [InlineData(2, 0)]
    [InlineData(-3, 0)]
    public void RadiationFollowsOverlappingCrownHeight(int rise, double overlap)
    {
        int tile=3*GroveFuel.Width+3;
        var floors=Enumerable.Repeat((byte)3,GroveFuel.Count).ToArray();
        floors[tile]=(byte)(3+rise);
        var grove=new GroveFuel(floors);
        Array.Clear(floors);
        grove.Restore(3,3,new TreeFuelState(10,1,0,.8));
        grove.Plant(4,3);
        grove.Plant(4,4);
        var water=new double[GroveFuel.Count];
        var dose=new float[GroveFuel.Count];
        grove.Step(water,dose);
        Assert.Equal(CanopyHeat.Radiation(.8f*overlap,0)*(1-.75*TreeFuel.StepSeconds),grove[tile+1]!.Heat,12);
        Assert.Equal(CanopyHeat.Radiation(0,.8f*overlap)*(1-.75*TreeFuel.StepSeconds),grove[tile+17]!.Heat,12);
        // Vertical transport can still reach a crown entirely above its neighbor.
        dose[tile+1]=.125f;
        grove.Step(water,dose);
        Assert.True(grove[tile+1]!.Heat>.1);
    }

    [Fact]
    public void JoinedStandSharesHeatAcrossBothOldBorders()
    {
        var size=new GroveExtent(24,12);
        int tile=15+7*size.Columns;
        var floors=new byte[size.Count];
        floors[tile+size.Columns]=1;
        var grove=new GroveFuel(size,floors);
        grove.Restore(15,7,new TreeFuelState(10,1,0,.8));
        grove.Plant(16,7);
        grove.Plant(15,8);
        grove.Plant(16,8);
        grove.Step(new double[size.Count],new float[size.Count]);
        double cooling=1-.75*TreeFuel.StepSeconds;
        Assert.Equal(CanopyHeat.Radiation(.8f,0)*cooling,grove[tile+1]!.Heat,12);
        Assert.Equal(CanopyHeat.Radiation(.4f,0)*cooling,grove[tile+size.Columns]!.Heat,12);
        Assert.Equal(CanopyHeat.Radiation(0,.8f)*cooling,grove[tile+size.Columns+1]!.Heat,12);
        Assert.Throws<ArgumentOutOfRangeException>(()=>grove.Plant(23,10));
        Assert.Throws<ArgumentOutOfRangeException>(()=>grove.Plant(22,11));
        Assert.Throws<ArgumentException>(()=>grove.Step(new double[128],new float[size.Count]));
        Assert.Throws<ArgumentException>(()=>new GroveFuel(size,new byte[128]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new GroveExtent(2,12));
        Assert.Throws<OverflowException>(()=>new GroveExtent(int.MaxValue,8));
    }

    [Fact]
    public void TerrainNeedsAllColumns() =>
        Assert.Throws<ArgumentException>(()=>new GroveFuel(new byte[127]));

    [Fact]
    public void OnlyUnburnedFuelCanLeaveDuringSetup()
    {
        int i=3*GroveFuel.Width+3;
        var grove=new GroveFuel();
        grove.Plant(3,3);
        grove.Plant(4,3);
        grove.Restore(5,3,new TreeFuelState(10,0,0,0));
        grove.Restore(6,3,new TreeFuelState(14,.25,0,0));
        grove.ClearBeforeStart(i);
        Assert.Null(grove[i]);
        Assert.Throws<InvalidOperationException>(()=>grove.ClearBeforeStart(i));
        Assert.Throws<InvalidOperationException>(()=>grove.ClearBeforeStart(i+2));
        Assert.Throws<InvalidOperationException>(()=>grove.ClearBeforeStart(i+3));
        grove.Step(new double[GroveFuel.Count],new float[GroveFuel.Count],i);
        Assert.Throws<InvalidOperationException>(()=>grove.ClearBeforeStart(i+1));
        Assert.Equal(0,grove[i+1]!.Heat);
    }

    [Fact]
    public void CollectionRemovesPreheatedWoodButCannotEraseFireDamage()
    {
        var grove=new GroveFuel();
        int tile=3*GroveFuel.Width+3;
        grove.Plant(3,3);
        grove.Plant(4,3);
        var dose=new float[GroveFuel.Count];
        var water=new double[GroveFuel.Count];
        dose[tile+1]=.2f;
        Assert.Throws<InvalidOperationException>(()=>grove.HarvestUnburned(tile+1));
        grove.Step(water,dose,tile);
        Assert.True(grove[tile+1]!.Heat>0);
        Assert.Throws<InvalidOperationException>(()=>grove.HarvestUnburned(tile));
        grove.HarvestUnburned(tile+1);
        Assert.Throws<InvalidOperationException>(()=>grove.Plant(4,3));
        Assert.Throws<InvalidOperationException>(()=>grove.HarvestUnburned(tile+1));
        for (int t=0;t<100;t++) grove.Step(water,dose);
        Assert.Null(grove[tile+1]);
        Assert.True(grove[tile]!.Spent>0);
    }

    [Fact]
    public void ResumingClosesThePreparationWindowEvenForUntouchedTrees()
    {
        var grove=new GroveFuel();
        grove.Restore(3,3,new TreeFuelState(14,0,0,0));
        grove.SealSetup();
        Assert.Throws<InvalidOperationException>(()=>grove.ClearBeforeStart(3+3*GroveFuel.Width));
    }

    [Fact]
    public void NeighborBurnsBeforeDiagonalAndWaterProtects()
    {
        var grove = new GroveFuel();
        int tile = 3*GroveFuel.Width+3;
        grove.Plant(3,3);
        grove.Plant(4,3);
        grove.Plant(2,3);
        grove.Plant(4,4);
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        water[tile-1] = .246;
        for (int t=0; t<120; t++)
            grove.Step(water,dose,t==0 ? tile : -1);
        Assert.True(grove[tile+1]!.Remaining < TreeFuel.Capacity);
        Assert.Equal(TreeFuel.Capacity,grove[tile+GroveFuel.Width+1]!.Remaining);
        Assert.Equal(TreeFuel.Capacity,grove[tile-1]!.Remaining);
    }

    [Fact]
    public void RadiationUsesThePriorStepInBothDirections()
    {
        var grove = new GroveFuel();
        int tile = 3*GroveFuel.Width+3;
        for (int x=2;x<=4;x++) grove.Plant(x,3);
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        grove.Step(water,dose,tile);
        Assert.Equal(0,grove[tile+1]!.Heat);
        grove.Step(water,dose);
        Assert.True(grove[tile+1]!.Heat > 0);
        Assert.Equal(grove[tile-1]!.Heat,grove[tile+1]!.Heat);
        Assert.Throws<ArgumentOutOfRangeException>(()=>grove.Plant(0,3));
        Assert.Throws<InvalidOperationException>(()=>grove.Plant(2,3));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(20, false)]
    public void DrainedStripCanIgniteWhileNeighborsStillBurn(int seconds, bool spreads)
    {
        var grove = new GroveFuel();
        for (int x=2;x<=4;x++) grove.Plant(x,3);
        int middle = 3*GroveFuel.Width+3;
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        water[middle] = 1;
        grove.Step(water,dose,middle-1);
        grove.Step(water,dose,middle+1);
        for (int t=2;t<seconds/TreeFuel.StepSeconds;t++) grove.Step(water,dose);
        var protectedTree = grove[middle]!;
        Assert.Equal(TreeFuel.Capacity,protectedTree.Remaining);
        Assert.Equal(0,protectedTree.Rate);

        water[middle] = 0;
        for (int t=0;t<10/TreeFuel.StepSeconds;t++) grove.Step(water,dose);
        Assert.Equal(spreads,protectedTree.Remaining < TreeFuel.Capacity);
    }
}
