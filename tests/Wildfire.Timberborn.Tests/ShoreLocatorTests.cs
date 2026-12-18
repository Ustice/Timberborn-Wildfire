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
        Assert.Equal(first, NaturalWaterSourceShore.Nearest(entrance, candidates, bank => !bank.Equals(hot), (_, _) => true).Pickup);
        Assert.Equal(new BankSurvey(null, false), NaturalWaterSourceShore.Nearest(entrance, candidates,
            _ => false, (_, _) => throw new InvalidOperationException("Checked a hazardous bank")));
    }

    [Fact]
    public void ABlockedWaterTileDoesNotDisqualifyAnotherIntakeAtTheSameFooting()
    {
        var bank = new Vector3(.5f, 1, 1.5f);
        var blocked = new Vector3Int(0, 0, 1);
        var free = new Vector3Int(1, 1, 1);
        var farther = new Vector3(1.5f, 1, 2.5f);
        var candidates = new List<(Vector3Int, Vector3)> { (blocked, bank) };
        BankSurvey Survey() => NaturalWaterSourceShore.Nearest(new(.5f, 1, .5f), candidates,
            _ => true, (water, _) => water == free);
        Assert.Equal(new BankSurvey(null, true), Survey());
        candidates.Add((free, farther));
        Assert.Equal(new BankSurvey(farther, false), Survey());
        candidates.Add((free, bank));
        Assert.Equal(new BankSurvey(bank, false), Survey());
    }
}
