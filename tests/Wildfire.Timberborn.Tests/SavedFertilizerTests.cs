using System.Text.Json;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class SavedFertilizerTests
{
    [Fact]
    public void AWorkerCanOnlyFetchIntoAnEmptySatchel()
    {
        Check(FertilizerJobPhase.Fetching, 0);
        Assert.Throws<InvalidDataException>(() => Check(FertilizerJobPhase.Fetching, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(271429)]
    public void PendingDeliveriesKeepTheirDoseEvenAfterCancellation(int? plot)
    {
        foreach (var phase in new[] { FertilizerJobPhase.Approaching, FertilizerJobPhase.Ready })
        {
            Check(phase, 1, plot: plot);
            Assert.Throws<InvalidDataException>(() => Check(phase, 0, plot: plot));
        }
    }

    [Fact]
    public void BothPaidAndRejectedApplicationsCanFinish()
    {
        Check(FertilizerJobPhase.Ending, 0);
        Check(FertilizerJobPhase.Ending, 1);
        Check(null, 1);
        Check(FertilizerJobPhase.Idle, 1, returning: true);
        Assert.Throws<InvalidDataException>(() => Check(null, 2));
    }

    [Fact]
    public void ReturnNeedsItsOwnDoseEvenIfTheWarehouseDisappeared()
    {
        Check(null, 1, returning: true);
        Assert.Throws<InvalidDataException>(() => Check(null, 0, returning: true));
        Assert.Throws<InvalidDataException>(() => Check(FertilizerJobPhase.Ready, 1, returning: true));
    }

    [Fact]
    public void CheckRejectsJobValuesTheLoaderCannotResume()
    {
        Check(FertilizerJobPhase.Approaching, 1, hours: 4);
        Assert.Throws<InvalidDataException>(() => Check(FertilizerJobPhase.Approaching, 1, hours: 4.1f));
        Assert.Throws<InvalidDataException>(() => Check((FertilizerJobPhase)5, 1));
        Assert.Throws<InvalidDataException>(() => Check(null, 1, returning: true, hours: -1));
    }

    private static void Check(FertilizerJobPhase? phase, int dose, int? plot = null, bool returning = false, float hours = 0)
    {
        var state = new Dictionary<string, object>();
        if (phase.HasValue)
        {
            var job = new Dictionary<string, object> { ["Phase"] = (int)phase.Value };
            if (plot.HasValue) job["OrderCell"] = plot.Value;
            if (hours != 0) job["Hours"] = hours;
            state["Wildfire.FertilizerJob"] = job;
        }
        if (returning) state["Wildfire.FertilizerRecovery"] = new { Active = true, Hours = hours };
        if (dose > 0)
            state["Inventory:Wildfire.FertilizerSatchel"] = new
            {
                Storage = new { Goods = new[] { new { Good = "FertileAsh", Amount = dose } } }
            };
        SavedComponents.CheckSatchel(JsonSerializer.SerializeToElement(state));
    }
}
