using UnityEngine;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class ShoreLocatorTests
{
    [Fact]
    public void FindNearestDryFootingByHeightAndDistanceAndIgnoreAnUnsafeShortcut()
    {
        var entrance = new Vector3(4.5f, 3, 1.5f);
        var hot = new Vector3(4.5f, 3, 2.5f);
        var high = new Vector3(4.5f, 7, 1.5f);
        var first = new Vector3(6.5f, 3, 1.5f);
        var second = new Vector3(2.5f, 3, 1.5f);
        var candidates = new (Vector3Int, Vector3)[] { (default, high), (default, hot), (default, first), (default, second) };
        Assert.Equal(first, NaturalWaterSourceShore.Nearest(entrance, candidates, bank => !bank.Equals(hot)));
        Assert.Null(NaturalWaterSourceShore.Nearest(entrance, candidates, _ => false));
    }
}
