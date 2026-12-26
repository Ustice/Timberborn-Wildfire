using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Tests;

public sealed class AshHarvestCycleTests
{
    [Fact]
    public void StoppedWalkWithoutArrivalCannotAuthorizeCollection()
    {
        var cycle = new AshHarvestCycle(); cycle.Begin();
        Assert.Throws<InvalidOperationException>(() => cycle.Arrived(false));
        Assert.Equal(AshHarvestPhase.Approaching, cycle.Phase);
    }
    [Fact]
    public void ReadySnapshotIsEmptyAndHasNoAdmittedReceiptToReplay()
    {
        var cycle = Ready();
        var restored = new AshHarvestCycle(); restored.Restore((int)cycle.Phase, cycle.Hours);
        restored.ValidateCargo(false, false, 0);
        Assert.Throws<InvalidOperationException>(() => restored.ValidateCargo(true, true, 1));
        Assert.Equal(AshHarvestPhase.ReadyToCollect, restored.Phase);
    }
    [Theory]
    [InlineData(0, AshHarvestPhase.Idle)]
    [InlineData(1, AshHarvestPhase.Returning)]
    public void ExactReceiptControlsWhetherNativeCargoIsExpected(byte receipt, AshHarvestPhase expected)
    {
        var cycle = Ready(); cycle.Received(receipt);
        Assert.Equal(expected, cycle.Phase);
        cycle.ValidateCargo(receipt == 1, receipt == 1, receipt);
        if (receipt == 1)
        {
            cycle.Hold();
            var restored = new AshHarvestCycle(); restored.Restore((int)cycle.Phase, cycle.Hours);
            Assert.Throws<InvalidOperationException>(() => restored.ValidateCargo(false, false, 0));
            Assert.Throws<InvalidOperationException>(() => restored.ValidateCargo(true, true, 2));
            Assert.Throws<InvalidOperationException>(() => restored.ValidateCargo(true, false, 1));
        }
    }
    [Fact]
    public void WaitingForStorageDelaysTheNextSearchWithoutChangingCargo()
    {
        var cycle = Ready();
        cycle.Received(1);
        Assert.False(cycle.WaitingForStorage);
        cycle.Hold();
        cycle.Advance(.0625f);
        Assert.True(cycle.WaitingForStorage);
        var restored = new AshHarvestCycle();
        restored.Restore((int)cycle.Phase, cycle.Hours);
        Assert.True(restored.WaitingForStorage);
        restored.Advance(.0625f);
        Assert.False(restored.WaitingForStorage);
        restored.ValidateCargo(true, true, 1);
        restored.Return();
        Assert.Equal(0, restored.Hours);
        Assert.False(restored.WaitingForStorage);
    }

    [Fact]
    public void MultipleOrUnexpectedReceiptCannotMintAnExtraUnit()
    {
        var cycle = Ready();
        Assert.Throws<InvalidOperationException>(() => cycle.Received(2));
        cycle.Received(1);
        Assert.Throws<InvalidOperationException>(() => cycle.Received(1));
    }
    [Theory]
    [InlineData(6, 0)]
    [InlineData(-1, 0)]
    [InlineData(3, -1)]
    public void UnknownOrTransientReceiptPhaseIsNotResumable(int phase, float hours)
    {
        Assert.Throws<InvalidOperationException>(() => new AshHarvestCycle().Restore(phase, hours));
    }
    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 1)]
    [InlineData(7, 0)]
    public void OnlyTheChosenDepositCanSettleThePickup(byte band, byte collected)
    {
        var cycle = new AshHarvestCycle();
        cycle.SelectDeposit(12, band);
        cycle.Restore((int)AshHarvestPhase.ReadyToCollect, 0);
        Assert.Equal(new FireSimAshCollectionInput(12, 1, band), cycle.Pickup);

        var receipt = new FireSimAshCollectionReceipt(12, 1, collected, band);
        byte otherBand = band == 7 ? (byte)4 : (byte)7;
        Assert.Throws<InvalidOperationException>(() => cycle.RequireReceipt(receipt with { RequiredContamination = otherBand }));
        Assert.Throws<InvalidOperationException>(() => cycle.RequireReceipt(receipt with { CellIndex = 13 }));
        Assert.Throws<InvalidOperationException>(() => cycle.RequireReceipt(receipt with { Requested = 2 }));
        Assert.Throws<InvalidOperationException>(() => cycle.RequireReceipt(receipt with { Collected = 2 }));
        cycle.RequireReceipt(receipt);
        cycle.Received(collected);
        Assert.Throws<InvalidOperationException>(() => cycle.RequireReceipt(receipt));
    }

    [Fact]
    public void AnUnselectedDepositCannotAcceptAZeroReceipt() =>
        Assert.Throws<InvalidOperationException>(() => Ready().RequireReceipt(default));

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    [InlineData(256)]
    public void ValidateSavedContaminationBeforeNarrowingToAByte(int band) =>
        Assert.Throws<InvalidOperationException>(() => new AshHarvestCycle().SelectDeposit(0, band));

    private static AshHarvestCycle Ready()
    {
        var cycle = new AshHarvestCycle(); cycle.Begin(); cycle.Arrived(true); cycle.Advance(.1f); return cycle;
    }
}
