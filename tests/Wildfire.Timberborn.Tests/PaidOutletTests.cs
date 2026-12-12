using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public class PaidOutletTests
{
    [Theory]
    [InlineData(80)]
    [InlineData(480)]
    public void RestoreOnlyTheOriginalPendingRelease(int delay)
    {
        var id=Guid.NewGuid();
        string paid=PaidOutlet.Capture(id,972,delay,1012);
        Assert.Equal(972,PaidOutlet.Restore(paid,id,delay,1012));
        Assert.Throws<InvalidDataException>(()=>PaidOutlet.Restore(paid,Guid.NewGuid(),delay,1012));
        Assert.Throws<InvalidDataException>(()=>PaidOutlet.Restore(paid,id,560-delay,1012));
        Assert.Throws<InvalidDataException>(()=>PaidOutlet.Restore(paid,id,delay,972+delay));
        Assert.Throws<InvalidDataException>(()=>PaidOutlet.Restore(paid,id,delay,972));
        Assert.Throws<InvalidDataException>(()=>PaidOutlet.Restore(paid+",0",id,delay,1012));
    }
}
