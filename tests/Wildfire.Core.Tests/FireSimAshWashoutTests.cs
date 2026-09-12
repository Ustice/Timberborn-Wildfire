using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class FireSimAshWashoutTests
{
    [Fact]
    public void WashoutRequiresExclusiveAcknowledgedAdmission()
    {
        var step = new FireSimStepCoordinator(1, 1);
        Assert.Throws<ArgumentException>(() => step.RegisterChange(new(0, WashOutAsh: 0)));
        Assert.Throws<ArgumentException>(() => step.TryTickWithInput(new Backend(), new(0, WashOutAsh: 1), () => { }));
        Assert.Throws<ArgumentException>(() => FireSimGpuProtocol.EncodeChange(new(0, SetWater: 0, WashOutAsh: 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => step.TryWashOutAsh(new Backend(), new(0, 4), _ => { }));
        Assert.Throws<ArgumentOutOfRangeException>(() => step.TryWashOutAsh(new Backend(), new(1, 1), _ => { }));
        Assert.Equal(0, step.PendingChangeCount);
    }

    [Fact]
    public void GpuReceiptDeterminesAmountAndContaminationBeforeListeners()
    {
        var step = new FireSimStepCoordinator(1, 2);
        var backend = new Backend { Removed = 1, Contamination = 7 };
        step.RegisterChange(new(0, SetAshContamination: 7));
        step.Subscribe(new Listener(() => backend.Events.Add("listener")));
        step.TryWashOutAsh(backend, new(0, 3), receipt =>
        {
            Assert.Equal(new FireSimAshWashoutReceipt(0, 3, 1, 7), receipt);
            backend.Events.Add("commit");
        });
        Assert.Equal(["reset", "apply", "simulate", "deltas", "swap", "receipt", "commit", "listener"], backend.Events);
        Assert.Equal(new FireSimChange(0, SetAshContamination: 7), backend.Changes[0]);
        Assert.Equal(new FireSimChange(0, WashOutAsh: 3), backend.Changes[1]);
        Assert.Equal(0, step.PendingChangeCount);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("identity")]
    [InlineData("contamination")]
    [InlineData("excess")]
    public void InvalidReceiptStopsDeliveryWithoutInventingAZero(string failure)
    {
        var step = new FireSimStepCoordinator(1, 1);
        var backend = new Backend { Failure = failure };
        int committed = 0;
        var error = Assert.Throws<FireSimStepInputException>(() => step.TryWashOutAsh(backend, new(0, 1), _ => committed++));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome);
        Assert.Equal(0, committed);
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void FullQueueDefersWithoutBackendWorkOrInputPersistence()
    {
        var step = new FireSimStepCoordinator(1, 1);
        var backend = new Backend();
        step.RegisterChange(new(0, AddAsh: 1));
        Assert.Null(step.TryWashOutAsh(backend, new(0, 1), _ => throw new Exception()));
        Assert.Empty(backend.Events);
        Assert.Equal(1, step.PendingChangeCount);
    }

    [Fact]
    public void CommitFailureIsIndeterminateAndCannotBeReplayed()
    {
        var step = new FireSimStepCoordinator(1, 1);
        var backend = new Backend();
        var error = Assert.Throws<FireSimStepInputException>(() => step.TryWashOutAsh(backend, new(0, 1), _ => throw new Exception("native write failed")));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome);
        Assert.Throws<InvalidOperationException>(() => step.TryWashOutAsh(backend, new(0, 1), _ => { }));
    }

    private sealed class Listener(Action callback) : IFireSimListener
    {
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas) => callback();
    }
    private sealed class Backend : IFireSimAshCollectionBackend
    {
        internal readonly List<string> Events = [];
        internal FireSimChange[] Changes = [];
        internal byte Removed = 1, Contamination;
        internal string? Failure;
        public void ResetDeltaCounter(uint tick) => Events.Add("reset");
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) { Events.Add("apply"); Changes = changes; }
        public void Simulate(uint tick) => Events.Add("simulate");
        public CellDelta[] ReadDeltas(uint tick) { Events.Add("deltas"); return []; }
        public void SwapBuffers(uint tick) => Events.Add("swap");
        public FireSimGpuChange ReadAppliedChange(int index)
        {
            Events.Add("receipt");
            var encoded = FireSimGpuProtocol.EncodeChange(Changes[index]);
            uint removed = Failure == "excess" ? 2u : Removed;
            return new(Failure == "identity" ? 1u : encoded.CellIndex, encoded.SetMask,
                encoded.AddFields | (removed << 27) | (Failure == "missing" ? 0 : FireSimGpuProtocol.CollectionReceiptValidMask),
                Failure == "contamination" ? 8u : Contamination);
        }
    }
}
