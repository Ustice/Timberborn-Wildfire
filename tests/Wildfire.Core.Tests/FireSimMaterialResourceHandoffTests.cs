namespace Wildfire.Core.Tests;

public sealed partial class FireSimMaterialHandoffCoordinatorTests
{
    [Fact]
    public void PaidInputFollowsCompleteOlderQueueAndMaterialWithoutAnotherTick()
    {
        var step = Coordinator(1); var backend = new Backend();
        step.RegisterChange(new(0, SetFuel: 3)); step.RegisterChange(new(0, SetHeat: 7));
        List<string> commits = [];
        using var listener = step.Subscribe(new ResourceCommitListener(() => commits.Add("listener")));
        var result = step.TryHandoffWithInput(backend, Replace(), new(0, AddWater: 3),
            receipt => { Assert.True(receipt.Accepted); commits.Add("material"); }, () => commits.Add("water"));
        Assert.Equal(1u, result!.Value.Tick); Assert.Equal(0, step.PendingChangeCount);
        Assert.Equal(new[] { "material", "water", "listener" }, commits);
        Assert.Equal((byte)3, backend.Changes[0].SetFuel); Assert.Equal((byte)7, backend.Changes[1].SetHeat);
        Assert.NotNull(backend.Changes[2].MaterialHandoff);
        Assert.Equal(new FireSimChange(0, AddWater: 3), backend.Changes[3]);
        Assert.Equal(1, backend.Uploads); Assert.True(step.TryGetMaterialArchive(A, out _));
    }

    [Theory]
    [InlineData("collect")]
    [InlineData("washout")]
    [InlineData("apply")]
    [InlineData("full")]
    public void PairedAshUsesItsOwnLastCommandReceiptAndConditionalCommit(string kind)
    {
        var step = Coordinator(1); var backend = new Backend();
        step.RegisterChange(new(0, SetHeat: 3));
        int material = 0, resources = 0;
        void Commit(FireSimMaterialHandoffReceipt receipt) { Assert.True(receipt.Accepted); material++; }
        if (kind == "collect")
            Assert.NotNull(step.TryHandoffWithAshCollection(backend, Replace(), new(1, 3), Commit,
                receipt => { Assert.Equal(new FireSimAshCollectionReceipt(1, 3, 1), receipt); resources++; }));
        else if (kind == "washout")
            Assert.NotNull(step.TryHandoffWithAshWashout(backend, Replace(), new(1, 3), Commit,
                receipt => { Assert.Equal(new FireSimAshWashoutReceipt(1, 3, 1, 7), receipt); resources++; }));
        else
        {
            backend.ApplicationOutcome = kind == "full" ? FireSimAshApplicationOutcome.Full : FireSimAshApplicationOutcome.Applied;
            var result = step.TryHandoffWithAshApplication(backend, Replace(), new(1, 3), Commit,
                receipt => { Assert.Equal((byte)1, receipt.Added); resources++; });
            Assert.Equal(backend.ApplicationOutcome, result!.Value.Receipt.Outcome);
        }
        Assert.Equal(1, material); Assert.Equal(kind == "full" ? 0 : 1, resources);
        Assert.Equal(2, backend.ResourceReadIndex); Assert.Equal(1u, step.CurrentTick);
    }

    [Fact]
    public void MissingResourceReceiptAfterMaterialCommitPoisonsWithoutNativeResourceMutation()
    {
        var step = Coordinator(); var backend = new Backend { MissingResourceReceipt = true };
        int commits = 0;
        var error = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffWithAshCollection(backend, Replace(),
            new(0, 1), _ => { }, _ => commits++));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome); Assert.Equal(0, commits);
        Assert.True(step.TryGetMaterialArchive(A, out _));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void RejectedMaterialCannotAuthorizePaymentForTheResourceAppliedToOldMaterial()
    {
        var step = Coordinator(); var backend = new Backend { Accepted = false }; int resources = 0;
        var error = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffWithInput(backend, Replace(),
            new(0, AddWater: 3), receipt => Assert.False(receipt.Accepted), () => resources++));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome); Assert.Equal(0, resources);
        Assert.Equal((byte)3, backend.Changes[^1].AddWater);
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void DeferredAndUnstartedPairedInputsKeepQueueAndDoNotPay()
    {
        var step = Coordinator(); var backend = new Backend { MaterialHandoffCapacity = 0 }; int resources = 0;
        step.RegisterChange(new(1, SetHeat: 2));
        Assert.Null(step.TryHandoffWithInput(backend, Replace(), new(0, AddWater: 3), _ => { }, () => resources++));
        Assert.Equal(0, backend.Uploads); Assert.Equal(1, step.PendingChangeCount);
        backend.MaterialHandoffCapacity = 2; backend.FailUpload = true;
        var error = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffWithInput(backend, Replace(),
            new(0, AddWater: 3), _ => { }, () => resources++));
        Assert.Equal(FireSimStepInputOutcome.NotApplied, error.Outcome); Assert.Equal(0, resources);
        Assert.Equal(1, step.PendingChangeCount); Assert.Equal(0u, step.CurrentTick);
    }

    [Fact]
    public void UntypedResourceMarkersAndInvalidCellsRejectBeforeMaterialAttempt()
    {
        var step = Coordinator(); var backend = new Backend();
        Assert.Throws<ArgumentException>(() => step.TryHandoffWithInput(backend, Replace(), new(0, CollectAsh: new(1)), _ => { }, () => { }));
        Assert.Throws<ArgumentOutOfRangeException>(() => step.TryHandoffWithAshWashout(backend, Replace(), new(2, 1), _ => { }, _ => { }));
        Assert.Equal(0, backend.Uploads);
        Assert.NotNull(step.TryHandoffWithInput(backend, Replace(), new(0, AddWater: 1), _ => { }, () => { }));
    }

    private sealed class ResourceCommitListener(Action observe) : IFireSimListener
    { public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas) => observe(); }
}
