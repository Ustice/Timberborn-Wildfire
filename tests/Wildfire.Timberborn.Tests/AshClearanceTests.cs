namespace Wildfire.Core.Tests;

public sealed class AshClearanceTests
{
    [Fact]
    public void StackingDoesNotRefreshTheDecayClockOrBuryWorkedSoil()
    {
        var service = new TimberbornAshFieldService();
        uint single = (WildfireTransportFieldState.Empty with { Ash = 1 }).Pack();
        uint both = (WildfireTransportFieldState.Empty with { Ash = 2 }).Pack();
        service.SyncFromTransportFields(1, [single, single], 7);
        var pile = service.Entries[0];
        Assert.True(pile.CanStackWith(service.Entries[1]));
        Assert.False(pile.CanStackWith(pile with { UpdatedDayNumber = 8 }));
        Assert.False(pile.CanStackWith(pile with { SourceKind = TimberbornAshSourceKind.WorkedSoil }));
        Assert.False(pile.CanStackWith(pile with { IsActiveSource = true }));
        service.RecordMove(0, 1);
        service.SyncFromTransportFields(2, [0, both], 12);
        Assert.Equal(2, service.Entries[1].LooseStrength);
        Assert.Equal(7, service.Entries[1].UpdatedDayNumber);
    }

    [Fact]
    public void ARelocatedPileKeepsItsDecayDateAndNeverTakesTheBoundDose()
    {
        var service = new TimberbornAshFieldService();
        uint mixed = (WildfireTransportFieldState.Empty with { Ash = 3 }).Pack();
        uint loose = (WildfireTransportFieldState.Empty with { Ash = 2 }).Pack();
        uint bound = (WildfireTransportFieldState.Empty with { Ash = 1 }).Pack();
        service.RecordApplication(0);
        service.SyncFromTransportFields(1, [mixed, 0], 7);
        service.RecordMove(0, 1);
        service.SyncFromTransportFields(2, [bound, loose], 12);
        Assert.Equal(1, service.Entries[0].BoundStrength);
        Assert.Equal(0, service.Entries[1].BoundStrength);
        Assert.Equal(2, service.Entries[1].LooseStrength);
        Assert.Equal(7, service.Entries[1].UpdatedDayNumber);
        var loaded = new TimberbornAshFieldService();
        loaded.RestoreSnapshot(2, service.SaveSnapshot(), 12);
        Assert.Equal(7, loaded.Entries[1].UpdatedDayNumber);
        Assert.Equal(1, loaded.Entries[0].BoundStrength);
    }

    [Fact]
    public void WashedAwayDestinationDoesNotAgeLaterFallout()
    {
        var service = new TimberbornAshFieldService();
        uint pile = (WildfireTransportFieldState.Empty with { Ash = 1, AshContamination = 7 }).Pack();
        service.SyncFromTransportFields(1, [pile, 0], 7);
        service.RecordMove(0, 1);
        service.SyncFromTransportFields(2, [0, 0], 9);
        service.SyncFromTransportFields(3, [0, pile], 10);
        Assert.Equal(10, service.Entries[1].UpdatedDayNumber);
    }
}
