using Wildfire.Core;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Tests;

public sealed class PlantRegistrationSurveyTests
{
    private static readonly FireGrid Grid = new(3, 1, 1);

    [Fact]
    public void MembershipChangesRefreshCountsEvenWhenTheTotalNumberOfPlantsStaysTheSame()
    {
        var damage = NewLedger();
        var survey = new PlantRegistrationSurvey();
        var pine = Plant("pine", "Pine", 0, 1);
        var oak = Plant("oak", "Oak", 1, 2);
        damage.RegisterTargets(Grid, [pine, oak]);

        var original = survey.Read(damage);
        Assert.Equal(new TimberbornTreeBurnTargetRegistrationSummary(2, 3), original.Trees);
        Assert.Equal(default, original.Crops);
        Assert.Equal(original, survey.Read(damage));

        var crop = Plant("seedling", "Carrot", 1, 2);
        damage.ReconcileNativeChanges(Grid, [oak.TargetKey, crop.TargetKey], [crop]);
        var mixed = survey.Read(damage);
        Assert.Equal(new TimberbornTreeBurnTargetRegistrationSummary(1, 2), mixed.Trees);
        Assert.Equal(new TimberbornCropBurnTargetRegistrationSummary(1, 2), mixed.Crops);

        damage.ReconcileNativeChanges(Grid, [pine.TargetKey], []);
        Assert.Equal(default, survey.Read(damage).Trees);
    }

    [Fact]
    public void SuspendedFootprintsStillCountEvenWhenActiveOwnersNoLongerOverlap()
    {
        var survey = new PlantRegistrationSurvey();
        var damage = NewLedger();
        var pine = Plant("pine", "Pine", 0, 1);
        var oak = Plant("oak", "Oak", 1, 2);
        damage.RegisterTargets(Grid, [pine, oak]);
        Assert.True(damage.SuspendTarget(oak.TargetKey));

        Assert.Equal(0, damage.LastRegistrationSummary.OverlappingCellCount);
        Assert.Equal(new TimberbornTreeBurnTargetRegistrationSummary(2, 3), survey.Read(damage).Trees);
        Assert.True(damage.RemoveTarget(oak.TargetKey));
        Assert.Equal(new TimberbornTreeBurnTargetRegistrationSummary(1, 2), survey.Read(damage).Trees);
    }

    [Fact]
    public void AReplacementSettlementCannotInheritPlantCounts()
    {
        var survey = new PlantRegistrationSurvey();
        var first = NewLedger();
        var second = NewLedger();
        first.RegisterTargets(Grid, [Plant("plant", "Pine", 0)]);
        second.RegisterTargets(Grid, [Plant("plant", "Carrot", 0)]);
        Assert.Equal(1, survey.Read(first).Trees.TargetCount);
        Assert.Equal(default, survey.Read(null));
        var replaced = survey.Read(second);
        Assert.Equal(0, replaced.Trees.TargetCount);
        Assert.Equal(1, replaced.Crops.TargetCount);
    }

    private static TimberbornBurnDamageTargetRegistration Plant(string id, string spec, params int[] cells) =>
        new(new(id), spec, cells.Select(x => new TimberbornCellCoordinates(x, 0, 0)).ToArray());

    private static TimberbornBurnDamageService NewLedger() => new(
        new TimberbornBurnDamageDescriptorCatalog([
            new("Pine", TimberbornBurnDamageTargetKind.Tree, TimberbornBurnMaterialKind.Wood),
            new("Oak", TimberbornBurnDamageTargetKind.Resource, TimberbornBurnMaterialKind.Wood,
                resourceYields: [new("Log", 1)]),
            new("Carrot", TimberbornBurnDamageTargetKind.Crop, TimberbornBurnMaterialKind.Organic)
        ]), new TimberbornBurnDamageCapacityCalculator());
}
