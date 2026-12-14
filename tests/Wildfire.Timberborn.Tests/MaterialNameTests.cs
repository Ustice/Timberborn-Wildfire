using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialNameTests
{
    [Theory]
    [InlineData("Pine", "Pine")]
    [InlineData("BlueberryBush(Clone)", "BlueberryBush")]
    [InlineData("WaterTank.IronTeeth(Clone)", "WaterTank.IronTeeth")]
    public void ExactTemplateOrOneInstanceSuffixConfirmsTheOriginalSpelling(string name, string template)
    {
        Assert.True(TimberbornMaterialName.MatchesTemplate(name, template));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("(Clone)", "")]
    [InlineData("Pine(Clone)", "Oak")]
    [InlineData("Pine(Clone)", "pine")]
    [InlineData("Pine(Clone)(Clone)", "Pine")]
    [InlineData("Pine(Clone) ", "Pine")]
    [InlineData("Pine (Clone)", "Pine")]
    [InlineData("HeavyPine(Clone)", "Pine")]
    [InlineData("WaterTank.IronTeeth(Clone)", "WaterTank.Folktails")]
    public void AmbiguousSpellingsNeedTheLiveUnityName(string name, string template)
    {
        Assert.False(TimberbornMaterialName.MatchesTemplate(name, template));
    }
}
