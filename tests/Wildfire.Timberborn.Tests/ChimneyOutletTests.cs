using UnityEngine;
using Wildfire.Timberborn.Ignition;

namespace Wildfire.Timberborn.Tests;

public sealed class ChimneyOutletTests
{
    [Fact]
    public void VentClearsOnlyItsOwnContiguousRoofInTheChimneyColumn()
    {
        using var native = new NativeRuntimeContracts<ChimneyOutletTests>();
        native.Run(nameof(CheckRoofs));
    }

    private static void CheckRoofs()
    {
        // Day 452. The first layer above the Bakery attachment is still solid.
        var bakery = new Vector3(48.99f, 7.83f, 40.01f);
        Vector3Int[] roof = [new(48, 40, 8), new(49, 40, 9), new(48, 40, 10)];
        Assert.Equal(new Vector3Int(48, 40, 9), ChimneyOutlet.Above(bakery, roof));
        Assert.Equal(new Vector3Int(48, 40, 8), ChimneyOutlet.Above(bakery, []));

        var smelter = new Vector3(25.546f, 11.5f, 37f);
        Assert.Equal(new Vector3Int(25, 37, 12), ChimneyOutlet.Above(smelter, [new(25, 37, 11)]));
    }
}
