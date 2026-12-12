namespace Wildfire.Core.Tests;

public class WaterReserveTests
{
    [Theory]
    [InlineData(177, 100, true)]
    [InlineData(177, 147, true)]
    [InlineData(177, 148, false)]
    [InlineData(29, 0, false)]
    [InlineData(30, 0, true)]
    [InlineData(0, 100, false)]
    [InlineData(int.MaxValue, int.MaxValue, false)]
    public void RejectReleasesThatWouldDipIntoProtectedStock(int free, int minimum, bool allowed)
    {
        Assert.Equal(allowed, new WaterReserve(minimum).CanRelease(free,30));
    }

    [Fact]
    public void RejectInvalidRequests()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WaterReserve(-1));
        var reserve = new WaterReserve(0);
        Assert.Throws<ArgumentOutOfRangeException>(() => reserve.CanRelease(-1,30));
        Assert.Throws<ArgumentOutOfRangeException>(() => reserve.CanRelease(30,0));
    }
}
