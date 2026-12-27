using System.Text.Json;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class SavedRuntimeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(6_000_000)]
    [InlineData(9_999_999)]
    public void APartialIntervalSurvivesThePackageCheck(int ticks)
    {
        SavedRuntime.CheckFirePhase(JsonSerializer.SerializeToElement(new { FirePhaseTicks = ticks }));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"FirePhaseTicks":-1}""")]
    [InlineData("""{"FirePhaseTicks":10000000}""")]
    [InlineData("""{"FirePhaseTicks":0.5}""")]
    [InlineData("""{"FirePhaseTicks":"0"}""")]
    public void ARejectedOrMissingPhaseCannotProveSaveContinuity(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Throws<InvalidDataException>(() => SavedRuntime.CheckFirePhase(document.RootElement));
    }

    [Theory]
    [InlineData(TimberbornInitialBodyShape.Unknown)]
    [InlineData(TimberbornInitialBodyShape.Brush)]
    public void ThornProfileFollowsTheSavedShapeAcrossMigration(TimberbornInitialBodyShape shape)
    {
        var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Thorns(Clone)", shape,
            [new(default, 0)], [], [], null);
        var witness = OwnedNativeDefinitionWitness.Capture(body, []);
        SavedRuntime.CheckProfile(witness, TimberbornBurnableCatalog.FromBlueprintRoot());
    }

    [Fact]
    public void AnUpgradedThornCannotKeepTheLegacyInertProfile()
    {
        var catalog = TimberbornBurnableCatalog.FromBlueprintRoot();
        var inert = catalog.Lookup("Thorns(Clone)");
        var witness = new OwnedNativeDefinitionWitness(Guid.NewGuid(), "Thorns(Clone)",
            TimberbornInitialBodyShape.Brush, inert, [default], [], null, []);
        Assert.Throws<InvalidDataException>(() => SavedRuntime.CheckProfile(witness, catalog));
    }
}
