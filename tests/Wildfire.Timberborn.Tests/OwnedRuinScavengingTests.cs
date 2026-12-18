using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody Ruin(int amount, string good = "ScrapMetal",
        int capacity = 75, bool enabled = true) => new(A, "RuinColumnH5", TimberbornInitialBodyShape.Unknown,
        [new(new(0, 0, 0), 3)], [new(TimberbornCapturedYieldRole.Unclassified,
            "Scrap", good, amount, good, capacity, false, enabled)], [], null);

    [Fact]
    public void ScavengingChangesTheReadingWithoutChangingTheInertLayout()
    {
        var first = Ruin(75);
        var next = Ruin(74);
        var previous = ObserveBodies([first, Tree(B, 4)]).CurrentWorld;
        var roles = previous.InventoryDeclarations!.Bodies[0];
        var current = previous.RefreshBodies([new(0, next, roles)]);
        Assert.NotNull(current);
        Assert.Same(previous.Bodies[1], current.Bodies[1]);
        Assert.Equal(75, previous.Bodies[0].Yields.Single().ActualAmount);
        Assert.Equal(74, current.Bodies[0].Yields.Single().ActualAmount);
        Assert.False(previous.SameReadings(current));
        Assert.Equal(MaterialLayoutChange.None, previous.CompareLayout(current, new()));
        Assert.Equal(MaterialLayoutChange.YieldAmount, first.CompareLayout(next, exactStock: true));
        Assert.Null(previous.RefreshBodies([new(0, Ruin(74, capacity: 80), roles)]));
        Assert.Null(previous.RefreshBodies([new(0, Ruin(0), roles)]));
        Assert.Null(previous.RefreshBodies([new(0, Ruin(0, enabled: false), roles)]));
        foreach (var good in new[] { "Log", "Explosives", "MissingGood" })
            Assert.NotEqual(MaterialLayoutChange.None, Ruin(75, good).CompareLayout(Ruin(74, good), exactStock: false));
    }

    [Fact]
    public void ScavengedRuinSurvivesReloadAndASecondPickupDuringPlanningStillInvalidatesTheStep()
    {
        using var f = new Fixture([Ruin(75), Tree(B, 4)]);
        f.LifecycleStep();
        var registry = f.Session.Registry;
        f.Current = ObserveBodies([Ruin(74), Tree(B, 4)]);
        f.LifecycleStep();
        Assert.Same(registry, f.Session.Registry);
        var saved = f.Save();
        f.AssertCompleteRestore(saved);
        f.AfterCapture = () => f.Current = ObserveBodies([Ruin(73), Tree(B, 4)]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.AfterCapture = null;
        f.LifecycleStep();
        f.AssertCompleteRestore(f.Save());
    }
}
