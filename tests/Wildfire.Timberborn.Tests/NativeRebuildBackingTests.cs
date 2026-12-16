using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRebuildBackingTests
{
    private static readonly TimberbornBurnDamageResourceStack[] Cost = [new("Log", 40)];

    [Theory]
    [InlineData("Platform.Folktails", true, true)]
    [InlineData("Platform.IronTeeth", true, true)]
    [InlineData("Platform.Emberpelts", false, false)]
    [InlineData("DoublePlatform.IronTeeth", false, false)]
    [InlineData("TriplePlatform.Folktails", false, false)]
    [InlineData("MetalPlatform.Folktails", false, false)]
    [InlineData("SmallWarehouse.Folktails", true, false)]
    [InlineData("HaulingPost.IronTeeth", true, false)]
    [InlineData("Barrack.IronTeeth", true, false)]
    public void OnlyKnownTemplatesOfferTheirRebuildPolicy(string template, bool supported, bool deck)
    {
        Assert.Equal(supported, TimberbornOwnedStructureRebuildApi.Supports(template));
        Assert.Equal(deck, TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template));
    }

    [Theory]
    [InlineData("PowerShaft.Folktails", true)]
    [InlineData("VerticalPowerShaft.Folktails", true)]
    [InlineData("PowerShaft.IronTeeth", true)]
    [InlineData("VerticalPowerShaft.IronTeeth", true)]
    [InlineData("PowerShaft.Emberpelts", false)]
    [InlineData("PowerShaftUpward.Folktails", false)]
    [InlineData("GeothermalEngine.Folktails", false)]
    public void OnlyCurrentBaseFactionShaftsUsePlacementOnlyReconstruction(string template, bool supported)
    {
        Assert.Equal(supported, TimberbornOwnedStructureRebuildApi.Supports(template));
        Assert.Equal(supported, TimberbornOwnedStructureRebuildApi.IsPowerShaft(template));
        Assert.False(TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template));
    }

    [Fact]
    public void ImportedEmptyOrFullyPaidBackingMayBeDiscardedWithoutARefund()
    {
        TimberbornOwnedStructureRebuildApi.RequireDiscardableBacking([], Cost);
        TimberbornOwnedStructureRebuildApi.RequireDiscardableBacking(Cost, Cost);
    }

    [Theory]
    [InlineData("Log", 1)]
    [InlineData("Log", 41)]
    [InlineData("Plank", 40)]
    public void PartialExcessOrForeignBackingRequiresSeparateAccounting(string good, int amount)
    {
        var error = Assert.Throws<TimberbornStructureRebuildRefusal>(() =>
            TimberbornOwnedStructureRebuildApi.RequireDiscardableBacking([new(good, amount)], Cost));
        Assert.Equal("Wildfire.Recovery.Backing", error.LocalizationKey);
    }
}
