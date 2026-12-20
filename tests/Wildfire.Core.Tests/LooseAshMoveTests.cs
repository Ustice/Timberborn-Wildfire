namespace Wildfire.Core.Tests;

public sealed class LooseAshMoveTests
{
    private static readonly FireGrid Grid = new(6, 4, 2);
    private readonly uint[] _air = new uint[Grid.CellCount];

    private static uint Pile(byte amount, byte band = 0) =>
        (WildfireTransportFieldState.Empty with { Ash = amount, AshContamination = band }).Pack();

    [Fact]
    public void PreservesWholePileAndBandAndSkipsOccupiedTiles()
    {
        int from = Grid.ToIndex(0, 0, 1);
        _air[from] = Pile(3, 6);
        _air[from + 1] = Pile(1);
        int target = Grid.ToIndex(2, 0, 1);
        var move = LooseAshMove.Plan(Grid, _air, from, 0, i => i != from + Grid.Width, _ => false);
        Assert.Equal(new FireSimChange(from, SetAsh: 0, SetAshContamination: 0), move!.Value.Lift);
        Assert.Equal(new FireSimChange(target, SetAsh: 3, SetAshContamination: 6), move.Value.Drop);
        Assert.Equal(Pile(3, 6), _air[from]);
    }

    [Fact]
    public void LeavesWorkedSoilInPlaceAndNeverInventsAnExit()
    {
        _air[0] = Pile(1);
        Assert.Null(LooseAshMove.Plan(Grid, _air, 0, 1, _ => true, _ => false));
        _air[0] = Pile(3);
        Assert.Null(LooseAshMove.Plan(Grid, _air, 0, 1, i => i >= Grid.Width * Grid.Height, _ => false));
        var move = LooseAshMove.Plan(Grid, _air, 0, 1, _ => true, _ => false);
        Assert.Equal(new LooseAshMove(0, 1, 2, 0, 1), move);
    }

    [Fact]
    public void NeighboringSitesCannotShareADestination()
    {
        _air[0] = _air[2] = Pile(1);
        var available = new HashSet<int> { 1, 3 };
        var first = LooseAshMove.Plan(Grid, _air, 0, 0, available.Contains, _ => false)!.Value;
        available.Remove(first.Destination);
        Assert.Equal(1, first.Destination);
        Assert.Equal(3, LooseAshMove.Plan(Grid, _air, 2, 0, available.Contains, _ => false)!.Value.Destination);
    }

    [Fact]
    public void OpenGroundWinsOverACloserStack()
    {
        _air[0] = _air[1] = Pile(1);
        var move = LooseAshMove.Plan(Grid, _air, 0, 0, i => i is 1 or 2, _ => true);
        Assert.Equal(new LooseAshMove(0, 2, 1, 0, 0), move);
    }

    [Fact]
    public void AStackMustFitAndRetainTheSameContaminationBand()
    {
        _air[0] = Pile(2, 4);
        _air[1] = Pile(1, 3);
        _air[2] = Pile(2, 4);
        _air[3] = Pile(1, 4);
        _air[4] = Pile(1, 4);
        var move = LooseAshMove.Plan(Grid, _air, 0, 0, i => i < 5, i => i != 3);
        Assert.Equal(new FireSimChange(4, SetAsh: 3, SetAshContamination: 4), move!.Value.Drop);
        Assert.Null(LooseAshMove.Plan(Grid, _air, 0, 0, i => i < 4, i => i != 3));
    }

    [Fact]
    public void BothCommandsFitTogetherAndWaitForOlderAshEdits()
    {
        var step = new FireSimStepCoordinator(8, 4);
        Assert.True(step.CanQueueAshMoves(2));
        step.RegisterChange(new FireSimChange(1, SetWater: 0));
        Assert.False(step.CanQueueAshMoves(2));
        Assert.True(step.CanQueueAshMoves(1));
        step.RegisterChange(new FireSimChange(0, RemoveAsh: 1));
        Assert.False(step.CanQueueAshMoves(1));
    }
}
