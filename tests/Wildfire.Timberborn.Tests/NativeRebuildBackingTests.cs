using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRebuildBackingTests
{
    private static readonly TimberbornBurnDamageResourceStack[] Cost = [new("Log", 40)];

    [Theory]
    [InlineData("Folktails")]
    [InlineData("IronTeeth")]
    public void PassivePlatformsAndStaffedPostsUseDifferentRecoveryRules(string faction)
    {
        Assert.Equal(RebuildKind.Platform, RebuildTemplates.Classify("Platform." + faction));
        Assert.Equal(RebuildKind.HaulingPost, RebuildTemplates.Classify("HaulingPost." + faction));
        Assert.Equal(RebuildKind.Storage, RebuildTemplates.Classify("SmallWarehouse." + faction));
    }

    [Theory]
    [InlineData("Platform.Emberpelts")]
    [InlineData("DoublePlatform.IronTeeth")]
    [InlineData("TriplePlatform.Folktails")]
    [InlineData("MetalPlatform.Folktails")]
    public void OtherPlatformsCannotUseTheSinglePlatformRule(string template)
    {
        Assert.Equal(RebuildKind.Unsupported, RebuildTemplates.Classify(template));
    }

    [Theory]
    [InlineData("PowerShaft.Folktails", true)]
    [InlineData("VerticalPowerShaft.Folktails", true)]
    [InlineData("PowerShaft.IronTeeth", true)]
    [InlineData("VerticalPowerShaft.IronTeeth", true)]
    [InlineData("PowerShaft.Emberpelts", false)]
    [InlineData("PowerShaftUpward.Folktails", false)]
    [InlineData("PowerWheel.Folktails", false)]
    public void OnlyCurrentBaseFactionShaftsUsePlacementOnlyReconstruction(string template, bool supported)
    {
        Assert.Equal(supported ? RebuildKind.Shaft : RebuildKind.Unsupported, RebuildTemplates.Classify(template));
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
