using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRebuildBackingTests
{
    private static readonly TimberbornBurnDamageResourceStack[] Cost = [new("Log", 40)];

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
