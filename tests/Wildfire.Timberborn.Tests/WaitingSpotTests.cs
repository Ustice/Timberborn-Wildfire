using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class WaitingSpotTests
{
    private readonly FireGrid _grid = new(7, 7, 2);
    private readonly uint[] _air = new uint[98];
    private FireFieldObservation Field => new(7, 7, 2, new ushort[98], _air);
    private static readonly Vector3 Start = new(3.5f, 0, 3.5f);
    private static readonly uint Smoke = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
    private static bool NoSearch(Vector3 _) => throw new InvalidOperationException("Unexpected route search");

    [Theory]
    [InlineData(0, 1, 0, true)]
    [InlineData(0, 7, 0, false)]
    [InlineData(0, 1, 4, false)]
    [InlineData(2, 0, 0, false)]
    public void WalkableEdgeOfPlumeUsesResidentExposureForIdleWaits(byte steam, byte smoke, byte grade, bool canWait)
    {
        _air[_grid.ToIndex(2, 4, 0)] = new WildfireTransportFieldState(steam, smoke, grade, 0, 0, false).Pack();
        Assert.InRange(FireSafetyField.Hazards(Field).Risk(FireSafetyField.Point(Start)), 0, 1);
        Assert.Equal(canWait, FireSafetyField.CanWait(Field, Start));
        Assert.Equal(canWait, FireSafetyField.FindWaitingSpot(Field, Start, null, _ => true) == null);
    }

    [Fact]
    public void WaitingChecksBreathingLayerAndDirectHeadHazards()
    {
        _air[_grid.ToIndex(2, 4, 1)] = Smoke;
        Assert.True(FireSafetyField.CanWait(Field, Start));
        Assert.False(FireSafetyField.CanWait(Field, new Vector3(-.5f, 0, 3.5f)));
        _air[_grid.ToIndex(3, 3, 1)] = Smoke;
        Assert.False(FireSafetyField.CanWait(Field, Start));
    }

    [Fact]
    public void SmokeOvertakingTheWorkerRequiresAReachableExitBeyondThePlume()
    {
        _air[_grid.ToIndex(3, 3, 0)] = Smoke;
        var clear = new Vector3(1.5f, 0, 3.5f);
        Assert.Equal(clear, FireSafetyField.FindWaitingSpot(Field, Start, null, p => p == clear));
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, Start, null, _ => false));
    }

    [Fact]
    public void OnlyExitAnUnsafeBuildingThroughAClearDoor()
    {
        var door = new Vector3(1.5f, 0, 3.5f);
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, Start, door, NoSearch));
        _air[_grid.ToIndex(3, 3, 1)] = Smoke;
        Assert.Equal(door, FireSafetyField.FindWaitingSpot(Field, Start, door, NoSearch));
        _air[_grid.ToIndex(1, 3, 0)] = Smoke;
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, Start, door, NoSearch));
    }

    [Fact]
    public void NoOutdoorSearchFromClearOrUnknownFooting()
    {
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, Start, null, NoSearch));
        var missing = Field with { TransportFields = Array.Empty<uint>() };
        Assert.Null(FireSafetyField.FindWaitingSpot(missing, Start, null, NoSearch));
    }

    [Fact]
    public void FilterHeadHazardsAndRejectUnreachableAir()
    {
        _air[_grid.ToIndex(2, 4, 0)] = Smoke;
        var east = new Vector3(4.5f, 0, 3.5f);
        Assert.Equal(east, FireSafetyField.FindWaitingSpot(Field, Start, null, _ => true));
        _air[_grid.ToIndex(4, 3, 1)] = Smoke;
        var south = new Vector3(3.5f, 0, 2.5f);
        Assert.Equal(south, FireSafetyField.FindWaitingSpot(Field, Start, null, _ => true));
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, south, null, NoSearch));
        int attempts = 0;
        Assert.Null(FireSafetyField.FindWaitingSpot(Field, Start, null, _ => { attempts++; return false; }));
        Assert.InRange(attempts, 1, 8);
    }
}
