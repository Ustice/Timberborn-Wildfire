using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public sealed class GroveTrialTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();

    public void Dispose() => folder.Delete(true);

    private void Mark(params string[] markers)
    {
        foreach (string marker in markers)
            File.WriteAllText(Path.Combine(folder.FullName,marker),"");
    }

    private GroveTrial Read(string? release=null, bool resuming=false, bool repeat=false) =>
        new(folder.FullName,release,resuming,repeat);

    [Fact]
    public void PacingAndCheckpointRequireDryStand()
    {
        Mark("paced","checkpoint");
        var setup=Read();
        Assert.Equal(6,setup.Pace);
        Assert.Equal(312,setup.Checkpoint);
        Assert.Throws<InvalidDataException>(()=>Read("early"));
        Mark("living-patch");
        Assert.Throws<InvalidDataException>(()=>Read(resuming:true));
    }

    [Fact]
    public void ManualReserveAndScriptedReserveUseDistinctInputs()
    {
        Mark("living-patch","apply-mortality","tank-reserve");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("interactive");
        Assert.NotNull(Read().Reserve);
        Mark("patch-channel");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("600,0",true)]
    [InlineData("816,480",true)]
    [InlineData("601,0",false)]
    [InlineData("600,7",false)]
    [InlineData("600,-24",false)]
    [InlineData("4776,48",false)]
    [InlineData("600,0,0",false)]
    public void GateScheduleIsAlignedAndWithinTrial(string input, bool valid)
    {
        Mark("living-patch","patch-channel");
        File.WriteAllText(Path.Combine(folder.FullName,"gate.csv"),input);
        if (valid)
        {
            var plan=Read();
            Assert.Equal(input,$"{plan.Release},{plan.DrainDelay}");
        }
        else Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("300","12",500,80)]
    [InlineData("420","72",700,480)]
    [InlineData("0","72",0,480)]
    [InlineData("301","12",-1,0)]
    [InlineData("300","13",-1,0)]
    [InlineData("450","72",-1,0)]
    public void PaidWindTrialUsesGameTime(string offset, string outlet, int ticks, int steps)
    {
        Mark("living-patch","paced","apply-mortality","native-wind");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),offset);
        File.WriteAllText(Path.Combine(folder.FullName,"sensor-outlet"),outlet);
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("tank-reserve");
        if (ticks<0)
        {
            Assert.Throws<InvalidDataException>(()=>Read());
            return;
        }
        var plan=Read();
        Assert.True(plan.Sensor);
        Assert.Equal(ticks,plan.OffsetTicks);
        Assert.Equal(steps,plan.DrainDelay);
        Assert.Equal(4800,plan.FinalStep);
        Mark("wind.csv");
        Assert.Equal(4800-4*ticks,Read().FinalStep);
        Mark("patch-channel");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("101",true)]
    [InlineData("96",false)]
    [InlineData("111",false)]
    [InlineData("-2",false)]
    [InlineData("145",false)]
    public void ReplaySparkMustBeInsideTheGrove(string tile, bool valid)
    {
        Mark("living-patch","paced","apply-mortality","native-wind","wind.csv");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),tile);
        if (valid)
        {
            Assert.Equal(101,Read().Ignition);
            Assert.Equal(3200,Read().FinalStep);
        }
        else Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void SecondFireNeedsColdDamageExport()
    {
        Mark("living-patch","apply-mortality","export-scars");
        Assert.Throws<InvalidDataException>(()=>Read(repeat:true));
        Mark("export-aftermath");
        Assert.Equal(23,Read(repeat:true).Ignition);
        Assert.Equal(67,Read().Ignition);
    }
}
