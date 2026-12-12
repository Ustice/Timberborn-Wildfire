namespace Wildfire.Timberborn.Tests;

public sealed partial class GroveTrialTests
{
    private void Set(string name,string value) => File.WriteAllText(Path.Combine(folder.FullName,name),value);

    [Fact]
    public void IgnitionChoiceKeepsEqualBurnTimeAndFitsTheWindRecording()
    {
        Mark("living-patch","apply-mortality","native-wind","wind.csv","trace-pines","paced","terrain","ridge-pines",
             "trace-traffic","export-aftermath","export-scars","forest","plan-break");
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
        Assert.False(trial.Planning);
        File.Delete(Path.Combine(folder.FullName,"irrigation"));
        Mark("plan-pond");
        Assert.True(Read().Planning);
        Assert.True(Read().Irrigation);
        Assert.False(Read().Traffic);
        Mark("pond-film");
        var film=Read();
        Assert.True(film.CaptureFrame(4));
        Assert.True(film.CaptureFrame(400));
        Assert.False(film.CaptureFrame(404));
        Assert.True(film.CaptureFrame(3200));
        Assert.Equal(275,Enumerable.Range(0,3201).Count(film.CaptureFrame));
        Set("weather-start","210");
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void ForestIncidentUsesTheUncutRecordedStand()
    {
        Mark("living-patch","apply-mortality","paced","native-wind","trace-pines",
            "save-incident","export-aftermath","export-scars","wind.csv","terrain","ridge-pines","forest");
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
}
