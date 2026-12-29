using System.Text.Json;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class SavedWardenTests
{
    [Theory]
    [InlineData(WardenPhase.Approaching)]
    [InlineData(WardenPhase.Applying)]
    [InlineData(WardenPhase.AwaitingApplication)]
    [InlineData(WardenPhase.Retargeting)]
    public void EachOutboundWardenNeedsTheirOwnWater(WardenPhase phase)
    {
        var saved = new SavedComponents();
        Read(saved, phase, loaded: true);
        Assert.Throws<InvalidDataException>(() => Read(saved, phase, loaded: false));
        Assert.Equal(1, saved.Wardens);
    }

    [Fact]
    public void ACommittedFoamShotLeavesWaterButNoSecondCartridge()
    {
        var saved = new SavedComponents();
        Read(saved, WardenPhase.AwaitingApplication, loaded: true, primed: true);
        Assert.Throws<InvalidDataException>(() => Read(saved, WardenPhase.Retargeting, loaded: true, primed: true));
    }

    [Fact]
    public void ARefillStartsEmptyAndWithdrawalsCanBringWaterBack()
    {
        var saved = new SavedComponents();
        Read(saved, WardenPhase.Fetching, loaded: false);
        Assert.Throws<InvalidDataException>(() => Read(saved, WardenPhase.Fetching, loaded: true));
        Read(saved, WardenPhase.Returning, loaded: true);
        Read(saved, WardenPhase.Returning, loaded: false);
        Assert.Equal(3, saved.Wardens);
    }

    private static void Read(SavedComponents saved, WardenPhase phase, bool loaded, bool primed = false)
    {
        var components = new Dictionary<string, object>
        {
            ["Wildfire.WardenExecutor"] = new { Phase = (int)phase, Hours = 0.125 }
        };
        if (loaded)
            components["Inventory:Wildfire.WardenEquipment"] = new
            {
                Storage = new { Goods = new[] { new { Good = "Water", Amount = 1 } } }
            };
        if (primed) components["Wildfire.WardenSprayer"] = new { Primed = true };
        var state = JsonSerializer.SerializeToElement(components);
        saved.ReadWarden(state, saved.ReadStock(state));
    }
}
