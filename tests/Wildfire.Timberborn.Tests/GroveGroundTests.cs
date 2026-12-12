using Wildfire.Core;
using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public sealed class GroveGroundTests
{
    [Fact]
    public void TheFarCornerSurvivesAndRequiresTheMatchingFootprint()
    {
        int count=GroveTrial.ForestExtent.Count;
        var ground=new GroveGround(true,count);
        ground.Add(count-1,new AshDeposit(3,.25));
        string encoded=ground.Encode();
        Assert.Throws<InvalidDataException>(()=>GroveGround.Read(encoded));
        Assert.Equal(ground.Total(),GroveGround.Read(encoded,count)[count-1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroundSurvivesTwoFiresAndPartialCollection(bool tag)
    {
        var ground=new GroveGround(tag);
        ground.Add(0,new AshDeposit(1,.2));
        ground.Add(101,new AshDeposit(4,2));
        ground.Add(127,new AshDeposit(3,0));
        var loaded=GroveGround.Read(ground.Encode());
        Assert.Equal(tag,loaded.TestTag);
        Assert.Equal(ground.Total(),loaded.Total());
        Assert.Equal(new AshDeposit(1,.5),loaded.Collect(101,1));
        loaded.Add(101,new AshDeposit(2,0));
        var again=GroveGround.Read(loaded.Encode());
        Assert.Equal(new AshDeposit(5,1.5),again[101]);
        Assert.Equal(ground[0],again[0]);
        Assert.Equal(ground[127],again[127]);
        Assert.Equal(new AshDeposit(9,1.7),again.Total());
        Assert.Equal(default,again.Collect(63,1));
        Assert.Equal(loaded.Encode(),again.Encode());
    }

    [Fact]
    public void ReadRejectsMissingDataAndInvalidMixtures()
    {
        string text=new GroveGround(false).Encode();
        Assert.Throws<InvalidDataException>(()=>GroveGround.Read(text[4..]));
        var bytes=Convert.FromBase64String(text);
        bytes[0]=2;
        Assert.Throws<InvalidDataException>(()=>GroveGround.Read(Convert.ToBase64String(bytes)));
        bytes[0]=0;
        BitConverter.GetBytes(1d).CopyTo(bytes,9);
        Assert.Throws<ArgumentOutOfRangeException>(()=>GroveGround.Read(Convert.ToBase64String(bytes)));
    }
}
