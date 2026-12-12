namespace Wildfire.Core.Tests;

public class PineDamageTests
{
    [Fact]
    public void ZeroGrowthCannotDieFromMissingFuel()
    {
        var seed = new TreeFuel(TreeFuel.InitialPine(0,false));
        seed.Step(0,1);
        Assert.Equal(PineDamage.Intact,seed.Damage);
    }

    [Fact]
    public void ScorchedPineSurvivesQuenchingAndReload()
    {
        var pine = new TreeFuel(TreeFuel.InitialPine(.5,false));
        pine.Step(0,1);
        for (int t=0;t<200;t++) pine.Step(1);
        Assert.Equal(0,pine.Rate);
        Assert.Equal(PineDamage.Scorched,pine.Damage);
        Assert.Equal(PineDamage.Scorched,new TreeFuel(pine.Capture()).Damage);
    }

    [Theory]
    [InlineData(.000055)] // Division followed by multiplication overshoots the fuel.
    [InlineData(.000015)] // The inverse rounding can leave a phantom ember.
    [InlineData(.025)]
    public void LastFractionOfFuelEndsOnThisStep(double left)
    {
        var pine = new TreeFuel(new TreeFuelState(left,1,0,0));
        pine.Step(0);
        Assert.Equal(0,pine.Remaining);
        Assert.Equal(PineDamage.Exhausted,pine.Damage);
        Assert.Equal(left / TreeFuel.StepSeconds,pine.Rate);
        var resumed = new TreeFuel(pine.Capture());
        resumed.Step(0);
        Assert.Equal(0,resumed.Rate);
        Assert.Equal(0,resumed.Remaining);
    }

    [Fact]
    public void ExhaustionIsPermanentEvenAfterTheFinalFlame()
    {
        var pine = new TreeFuel(TreeFuel.InitialPine(.25,true));
        for (int t=0;t<200;t++) pine.Step(0,t==0 ? 1 : 0);
        Assert.Equal(PineDamage.Exhausted,pine.Damage);
        pine = new TreeFuel(pine.Capture());
        pine.Step(1);
        Assert.Equal(0,pine.Rate);
        Assert.Equal(PineDamage.Exhausted,pine.Damage);
    }
}
