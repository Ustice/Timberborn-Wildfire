using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class StorageCreditTests
{
    private static readonly TimberbornResourceFuelCatalog Catalog = new([
        new("Log", 2, 3, false, false, true), new("Plank", 3, 3, false, false, true)]);

    private static OwnedConsequenceOwner Retired(int number, NativeBurnTargetFamily family = NativeBurnTargetFamily.Structure) =>
        new(new Guid(number, 0, 0, new byte[8]), family, OwnedBodyRetention.RetiredNativeOwner, null);

    [Fact]
    public void PartialFuelStaysWithTheExactFamilyOwnerAndGoodAcrossHistoryChanges()
    {
        var first = Retired(2);
        var last = Retired(6, NativeBurnTargetFamily.Stockpile);
        OwnedStorageCredit[] credits = [new(last.EntityId, "Log", 1, 2),
            new(first.EntityId, "Plank", 2, 3), new(first.EntityId, "Log", 1, 2)];
        var saved = new TimberbornOwnedConsequenceSnapshot([last, first], [], credits);
        var shifted = new TimberbornOwnedConsequenceSnapshot([last, Retired(3), first, Retired(1)], [], credits);
        var otherFamily = new TimberbornOwnedConsequenceSnapshot([first, Retired(6)], [], credits);

        var budget = new TimberbornStoredGoodFuelBudget();
        budget.Restore(saved, Catalog);
        Assert.True(budget.Matches(shifted, Catalog));
        Assert.False(budget.Matches(otherFamily, Catalog));
        var paid = budget.Select(first.TargetKey.StableId, [new(new("Log", 1), 2)], 1);
        Assert.Equal(1, Assert.Single(paid.Stacks).Amount);
        Assert.False(budget.Matches(saved, Catalog));

        var remaining = budget.Capture([last, first], Catalog);
        Assert.Equal(2, remaining.Length);
        Assert.Contains(remaining, c => c.EntityId == last.EntityId && c.ResourceId == "Log" && c.FractionalBudget == 1);
        Assert.Contains(remaining, c => c.EntityId == first.EntityId && c.ResourceId == "Plank" && c.FractionalBudget == 2);
    }

    [Fact]
    public void CaptureNeedsOneExactOwnerForEachBalance()
    {
        var owner = Retired(6, NativeBurnTargetFamily.Stockpile);
        var saved = new TimberbornOwnedConsequenceSnapshot([owner], [], [new(owner.EntityId, "Log", 1, 2)]);
        var budget = new TimberbornStoredGoodFuelBudget();
        budget.Restore(saved, Catalog);

        Assert.Throws<KeyNotFoundException>(() => budget.Capture([Retired(6)], Catalog));
        Assert.Throws<ArgumentException>(() => budget.Capture([owner, Retired(1), owner], Catalog));
        Assert.True(budget.Matches(saved, Catalog));
    }

    [Fact]
    public void IncompatibleLaterResourceLeavesNoEarlierCreditBehind()
    {
        var owner = Retired(1);
        var saved = new TimberbornOwnedConsequenceSnapshot([owner], [],
            [new(owner.EntityId, "Log", 1, 2), new(owner.EntityId, "Plank", 2, 3)]);
        var changed = new TimberbornResourceFuelCatalog([Catalog.Lookup("Log"), Catalog.Lookup("Plank") with { FuelValue = 4 }]);
        var budget = new TimberbornStoredGoodFuelBudget();
        Assert.Throws<ArgumentException>(() => budget.Restore(saved, changed));
        Assert.False(budget.HasCredit);
        budget.Restore(saved, Catalog);
        Assert.False(budget.Matches(saved, changed));
        Assert.True(budget.Matches(saved, Catalog));
    }
}
