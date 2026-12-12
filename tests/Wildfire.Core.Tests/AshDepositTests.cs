namespace Wildfire.Core.Tests;

public sealed class AshDepositTests
{
    [Fact]
    public void DustAndCleanAshMixByMass()
    {
        Assert.Equal(0, default(AshDeposit).Fraction);
        var mix = new AshDeposit(1, .5).Combine(new AshDeposit(9, 0));
        Assert.Equal(.05, mix.Fraction);
        var (basket, ground) = mix.Collect(4);
        Assert.Equal(4, basket.Mass);
        Assert.Equal(6, ground.Mass);
        Assert.Equal(mix.Fraction, basket.Fraction, 14);
        Assert.Equal(mix.Fraction, ground.Fraction, 14);
        Assert.Equal(mix, ground.Combine(basket));
        Assert.Equal((mix, default(AshDeposit)), mix.Collect(100));
        Assert.Equal((default(AshDeposit), mix), mix.Collect(0));
    }

    [Fact]
    public void PickupConservesMassForCleanMixedAndFullyTaggedDeposits()
    {
        var random = new Random(101);
        for (int i = 0; i < 5000; i++)
        {
            double mass = random.NextDouble() * 4;
            foreach (double tag in new[] {0, mass, Math.BitDecrement(mass), mass * random.NextDouble()})
            {
                var mix = new AshDeposit(mass, tag);
                foreach (double capacity in new[] {1e-12, Math.BitDecrement(mass), mass * random.NextDouble()})
                {
                    var (taken, left) = mix.Collect(capacity);
                    Assert.Equal(capacity, taken.Mass);
                    Assert.True(Math.Abs(mass - taken.Mass - left.Mass) < 1e-14);
                    Assert.True(Math.Abs(tag - taken.Tagged - left.Tagged) < 1e-14);
                    Assert.True(Math.Abs(mix.Fraction - taken.Fraction) < 1e-14);
                    Assert.True(Math.Abs(mix.Fraction - left.Fraction) < 1e-14);
                }
            }
        }
    }

    [Theory]
    [InlineData(-1,0)]
    [InlineData(double.PositiveInfinity,1)]
    [InlineData(double.NaN,0)]
    [InlineData(1,double.NaN)]
    [InlineData(0,1e-12)]
    [InlineData(.5,.6)]
    [InlineData(1,-.1)]
    public void RejectsImpossibleDeposits(double total, double tagged) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new AshDeposit(total, tagged));

    [Fact]
    public void RejectsInvalidCapacityAndOverflow()
    {
        var d = new AshDeposit(double.MaxValue, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => d.Collect(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.Collect(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.Combine(d));
    }
}
