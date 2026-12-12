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
    public void IgnitionChoiceKeepsEqualBurnTimeAndFitsTheWindRecording()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","forest","plan-break");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start","240");
        Set("ash-source","spark");
        Set("spark-tile","22");
        Assert.Throws<InvalidOperationException>(()=>Read().SetLateIgnition(true));
        Mark("plan-ignition");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("weather-start","210");
        var trial=Read();
        Assert.Equal(40,trial.SparkStep);
        Assert.Equal(3200,trial.FinalStep);
        trial.SetLateIgnition(true);
        Assert.Equal(240,trial.SparkStep);
        Assert.Equal(4800,trial.OffsetTicks*4+trial.FinalStep);
        Assert.Equal(3160,trial.FinalStep-trial.SparkStep);
        trial.SetLateIgnition(false);
        Assert.Equal(3200,trial.FinalStep);
        Assert.Throws<InvalidOperationException>(()=>trial.EncodeBurnPlan());
        trial.SubmitClearing("none");
        Assert.Equal("40,-1",trial.EncodeBurnPlan());
        Assert.Throws<InvalidOperationException>(()=>trial.SetLateIgnition(true));
        var delayed=Read();
        delayed.SetLateIgnition(true);
        delayed.SubmitClearing("north");
        Assert.Equal("240,142",delayed.EncodeBurnPlan());
        File.Delete(Path.Combine(folder.FullName,"plan-break"));
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ContinuingAnActiveBurnKeepsTheCutButIssuesNoSecondOrder()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain",
             "ridge-pines","export-aftermath","export-scars","forest","follow-burn");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start","210");
        Set("ash-source","spark");
        Set("spark-tile","22");
        var trial=Read();
        foreach (string? text in new[]{null,"","40,142","240,110","240,142,111"})
            Assert.Throws<InvalidDataException>(()=>trial.RestoreBurnPlan(text));
        trial.RestoreBurnPlan("240,142");
        Assert.Equal(142,trial.Harvested);
        Assert.Null(trial.ClearTiles);
        Assert.Equal(3400,trial.IncidentStep);
        Assert.Equal(6400,trial.FinalStep);
        Assert.Equal(3396,trial.WindStep(6396));
        Assert.Equal("240,142",trial.EncodeBurnPlan());
        Mark("trace-traffic","plan-break");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ObservingRootsDoesNotEnableUptakeAndOldIncidentsDoNotAcquireIt()
    {
        Mark("living-patch","apply-mortality","paced","native-wind","trace-pines","trace-roots",
            "export-aftermath","export-scars","wind.csv","terrain","ridge-pines");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("spark-tile","22");
        Set("ash-source","spark");
        Set("weather-start","240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("forest");
        Assert.True(Read().TraceRoots);
        Assert.False(Read().RootWater);
        Mark("root-water");
        Assert.True(Read().RootWater);
        Mark("save-incident");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void RiverbedRequiresNativeRootsAndWaterFromTheTank()
    {
        Mark("living-patch","apply-mortality","paced","native-wind","trace-pines","forest",
            "export-aftermath","export-scars","wind.csv","terrain","ridge-pines","irrigation");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("spark-tile","22");
        Set("ash-source","spark");
        Set("weather-start","240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("tank-reserve","160");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("root-water");
        var trial=Read();
        Assert.True(trial.Irrigation);
        Assert.True(trial.TraceRoots);
        Assert.Equal(Path.Combine(folder.FullName,"tank-reserve"),trial.Reserve);
        Set("weather-start","210");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ForestIncidentUsesTheUncutRecordedStand()
    {
        Mark("living-patch","apply-mortality","paced","native-wind","trace-pines",
            "save-incident","export-aftermath","export-scars","wind.csv","terrain","ridge-pines","forest");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("spark-tile","22");
        Set("ash-source","spark");
        Set("weather-start","240");
        Assert.Equal(1408,Read().IncidentStep);
        Set("spark-tile","21");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("spark-tile","22");
        Mark("trace-traffic");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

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
    public void InteractiveReplayUsesTheSameOutletTimesAsTheScriptedRun()
    {
        Mark("living-patch","apply-mortality","interactive");
        var fast=Read();
        Assert.Equal(480,fast.OutletSteps(false));
        Assert.Equal(0,fast.OutletSteps(true));
        Assert.Equal(12f,fast.GameSeconds(480));

        Mark("paced","native-wind","tank-reserve");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("wind.csv");
        var replay=Read();
        Assert.Equal(80,replay.OutletSteps(false));
        Assert.Equal(480,replay.OutletSteps(true));
        Assert.Equal(108.6f,replay.GameSeconds(724));
        Assert.Equal(480f,replay.GameSeconds(replay.FinalStep));
        File.WriteAllText(Path.Combine(folder.FullName,"sensor-outlet"),"12");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void InteractiveReplayRequiresPaymentAndCannotSaveAnIncident()
    {
        Mark("living-patch","apply-mortality","paced","interactive","native-wind","wind.csv","export-aftermath","export-scars");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"300");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("tank-reserve","save-incident");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void TreeTraceRequiresAnUninterruptedRecordedTrial()
    {
        Mark("trace-pines","living-patch","paced","native-wind","apply-mortality");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"300");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("wind.csv");
        Assert.True(Read().Trace);
        Mark("save-incident","export-aftermath","export-scars");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void FellingRequiresACompleteTraceAndAftermath()
    {
        Mark("fell-pines","living-patch","paced","native-wind","apply-mortality","wind.csv");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("trace-pines","export-aftermath");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("export-scars");
        Assert.True(Read().Fell);
    }

    [Fact]
    public void TrafficObservationDoesNotRequireFelling()
    {
        Mark("trace-traffic","living-patch","paced","native-wind","apply-mortality","wind.csv");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("trace-pines");
        var trial=Read();
        Assert.True(trial.Traffic);
        Assert.False(trial.Fell);
    }

    [Fact]
    public void DelayingJobsRequiresFelling()
    {
        Mark("cool-salvage","living-patch","paced","native-wind","apply-mortality","wind.csv",
            "trace-pines","export-aftermath","export-scars");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("fell-pines");
        Assert.True(Read().WaitForCooling);
    }

    [Theory]
    [InlineData("runners",30,75)]
    [InlineData("relay",29,102)]
    public void BucketRoutesPayOnceAndDeliverBeforeDrain(string name,int first,int last)
    {
        Mark("living-patch","apply-mortality","paced","native-wind","wind.csv","tank-reserve",
            "trace-pines","export-aftermath","export-scars");
        void Set(string marker,string text) => File.WriteAllText(Path.Combine(folder.FullName,marker),text);
        Set("weather-start","240");
        Set("spark-tile","101");
        Set("bucket-route",name);
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("sensor-outlet","12");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("sensor-outlet","72");
        var pours=Read().Buckets!.PourSteps.ToArray();
        Assert.Equal(6,pours.Length);
        Assert.Equal(4*first,pours.First());
        Assert.Equal(4*last,pours.Last());
        Assert.Equal(pours,pours.Distinct().OrderBy(i=>i));
        Assert.Equal(1,Read().Buckets!.Height);
        Set("channel-height","2");
        Assert.Equal(2,Read().Buckets!.Height);
        Set("channel-height","5");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("channel-height","1");
        Set("bucket-route","other");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void BucketMenuStartsWithDefaultPlanAndNoScriptedSensor()
    {
        Mark("living-patch","apply-mortality","paced","native-wind","wind.csv","tank-reserve",
            "trace-pines","export-aftermath","export-scars","interactive");
        void Set(string marker,string text) => File.WriteAllText(Path.Combine(folder.FullName,marker),text);
        Set("weather-start","240");
        Set("spark-tile","101");
        Set("channel-height","2");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("bucket-route","relay");
        var setup=Read();
        Assert.False(setup.Sensor);
        Assert.True(setup.Buckets!.Relay);
        Assert.Equal(2,setup.Buckets.Height);
        Assert.Equal(0,setup.Buckets.Delivered(115));
        Assert.Equal(1,setup.Buckets.Delivered(116));
        Assert.Equal(6,setup.Buckets.Delivered(408));
        Set("sensor-outlet","72");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("soil",false)]
    [InlineData("spark",true)]
    public void AshRequiresExplicitSourceAndTrace(string source,bool spark)
    {
        var marker=Path.Combine(folder.FullName,"ash-source");
        File.WriteAllText(marker,source);
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("living-patch","apply-mortality","paced","native-wind","wind.csv","trace-pines");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        var plan=Read();
        Assert.True(plan.Ash);
        Assert.Equal(spark,plan.TagSpark);
        Mark("export-aftermath");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("export-scars");
        Assert.True(Read().Ash);
        File.WriteAllText(marker,"");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("clean",false)]
    [InlineData("badwater",true)]
    public void PairedPoolIsIsolatedFromPaidOutletsAndArtificialTags(string water,bool bad)
    {
        void Set(string key,string text)=>File.WriteAllText(Path.Combine(folder.FullName,key),text);
        Set("soil-pool",water);
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced");
        Set("weather-start","240");
        Set("spark-tile","101");
        Set("ash-source","spark");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("ash-source","soil");
        Assert.Equal(bad,Read().BadwaterPool);
        Set("soil-pool","other");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("soil-pool",water);
        Mark("tank-reserve");
        Set("sensor-outlet","72");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void TerrainRequiresAMatchingDryPatch()
    {
        Mark("terrain");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        File.WriteAllText(Path.Combine(folder.FullName,"ash-source"),"spark");
        Assert.Throws<InvalidDataException>(()=>Read());
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"101");
        Assert.True(Read().Relief);
        Mark("tank-reserve");
        File.WriteAllText(Path.Combine(folder.FullName,"sensor-outlet"),"72");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ElevatedSparksRequireTheTwoLevelStudy()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","ridge-pines");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        File.WriteAllText(Path.Combine(folder.FullName,"ash-source"),"spark");
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"21");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("terrain");
        Assert.True(Read().RidgePines);
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"22");
        Assert.Equal(22,Read().Ignition);
        Assert.False(Read().CaptureFrame(48));
        Mark("ridge-film");
        var trial=Read();
        var frames=Enumerable.Range(0,3201).Where(trial.CaptureFrame).ToArray();
        Assert.Equal(200,frames.Length);
        Assert.Equal(48,frames.First());
        Assert.Equal(1640,frames.Last());
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"23");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ClearingsRequireAnAuditableNativeHarvest()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start","240");
        Set("ash-source","spark");
        Set("spark-tile","22");
        Set("clearing","corner");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("trace-traffic","export-aftermath","export-scars");
        Assert.Equal(new[]{23,38},Read().ClearTiles);
        Set("clearing","line");
        Assert.Equal(new[]{23,24},Read().ClearTiles);
        Set("clearing","other");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("clearing","east");
        Set("spark-tile","21");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void TimedHarvestRequiresOneEasternTargetAndExactHostTicks()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","forest");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start","240");
        Set("ash-source","spark");
        Set("spark-tile","22");
        Set("clearing","east");
        Assert.Null(Read().PreparationTicks);
        Set("preparation","0");
        Assert.Equal(0,Read().PreparationTicks);
        Set("preparation","135");
        Assert.Equal(225,Read().PreparationTicks);
        foreach (string bad in new[]{"-3","181","183","1"," "})
        {
            Set("preparation",bad);
            Assert.Throws<InvalidDataException>(()=>Read());
        }
        Set("preparation","180");
        Set("clearing","north");
        Assert.Throws<InvalidDataException>(()=>Read());
        Set("clearing","corner");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ProfileUsesTheSameUnfilmedTerrainRunForBothExchangeModes()
    {
        Mark("profile-exchange");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "export-aftermath","export-scars","forest");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        File.WriteAllText(Path.Combine(folder.FullName,"ash-source"),"spark");
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"22");
        Assert.True(Read().ProfileExchange);
        Mark("forest-film");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void WiderStandKeepsTheSameWorldSparkAndCuts()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","forest-film");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start","240");
        Set("ash-source","spark");
        Set("spark-tile","22");
        Set("clearing","corner");
        Assert.Throws<InvalidDataException>(()=>Read());
        Mark("forest");
        var plan=Read();
        Assert.Equal(3*32+14,plan.Ignition);
        Assert.Equal(new[]{3*32+15,4*32+14},plan.ClearTiles);
        Assert.True(plan.Film);
        Assert.Equal(200,Enumerable.Range(0,3201).Count(plan.CaptureFrame));
        Assert.False(plan.CaptureFrame(0));
        Assert.True(plan.CaptureFrame(3200));
        File.Delete(Path.Combine(folder.FullName,"clearing"));
        Mark("plan-break");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData("0","east",111)]
    [InlineData("90","north",142)]
    [InlineData("240","none",-1)]
    public void ForestPlannerUsesEqualWindowsAndWorldCoordinates(string start,string choice,int tile)
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","forest","plan-break");
        void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);
        Set("weather-start",start);
        Set("ash-source","spark");
        Set("spark-tile","22");
        var trial=Read();
        Assert.Equal(3200,trial.FinalStep);
        Assert.Equal(110,trial.Ignition);
        Assert.Equal(int.Parse(start)*5/3,trial.OffsetTicks);
        Assert.Throws<InvalidDataException>(()=>trial.SubmitClearing("corner"));
        trial.SubmitClearing(choice);
        Assert.Equal(tile<0 ? Array.Empty<int>() : new[]{tile},trial.ClearTiles);
        Assert.Throws<InvalidOperationException>(()=>trial.SubmitClearing(choice));
        Set("weather-start","270");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ClearingPlannerWaitsForOneChoice()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","plan-break");
        File.WriteAllText(Path.Combine(folder.FullName,"weather-start"),"240");
        File.WriteAllText(Path.Combine(folder.FullName,"ash-source"),"spark");
        File.WriteAllText(Path.Combine(folder.FullName,"spark-tile"),"22");
        var plan=Read();
        Assert.True(plan.PlanBreak);
        Assert.Null(plan.ClearTiles);
        plan.SubmitClearing("north");
        Assert.Equal(new[]{38},plan.ClearTiles);
        Assert.Throws<InvalidOperationException>(()=>plan.SubmitClearing("east"));
        var keep=Read();
        keep.SubmitClearing("none");
        Assert.Empty(keep.ClearTiles!);
        Mark("clearing");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void FilmTargetsOnlyTheTwoVisibleWindows()
    {
        Mark("ridge-film");
        Assert.Throws<InvalidDataException>(()=>Read());
        File.Delete(Path.Combine(folder.FullName,"ridge-film"));
        Mark("bucket-film");
        Assert.Throws<InvalidDataException>(()=>Read());
        var target=Enumerable.Range(0,3201).Where(GroveTrial.FilmStep).ToArray();
        Assert.Equal(262,target.Length);
        Assert.Equal(680,target.First());
        Assert.Equal(1280,target[150]);
        Assert.Equal(2000,target[151]);
        Assert.Equal(2880,target.Last());
        Assert.All(target,t=>Assert.Equal(0,t%4));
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
