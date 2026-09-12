using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshWashoutTransactionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void SaveAndReentryAreExcludedUntilTheGpuAndNativePairCompletes(byte removed)
    {
        var guard = new NativeResourceTransaction();
        var simulator = new Simulator { Removed = removed };
        float converted = 0;
        guard.TryWashOutAsh(simulator, new(0, 3), receipt =>
        {
            Assert.Throws<InvalidOperationException>(guard.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => guard.TransferInventory(() => { }));
            Assert.Throws<InvalidOperationException>(() => guard.CaptureAtRest(() => 0));
            Assert.Equal(removed, receipt.Removed);
            converted += receipt.Removed * .02f;
        });
        Assert.Equal(removed * .02f, converted);
        guard.ThrowIfSaveUnsafe();
        Assert.False(guard.IsIndeterminate);
    }

    [Fact]
    public void NativeFailureAfterWaterMutationPreventsSavingAndReplay()
    {
        var guard = new NativeResourceTransaction();
        var simulator = new Simulator();
        float converted = 0;
        var error = Assert.Throws<FireSimStepInputException>(() => guard.TryWashOutAsh(simulator, new(0, 1), receipt =>
        {
            converted += receipt.Removed * .02f;
            throw new IOException("native publication failed");
        }));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome);
        Assert.Equal(.02f, converted);
        Assert.True(guard.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(guard.ThrowIfSaveUnsafe);
        Assert.Throws<InvalidOperationException>(() => guard.TryWashOutAsh(simulator, new(0, 1), _ => converted += .02f));
        Assert.Equal(.02f, converted);
    }

    private sealed class Simulator : IFireSimAshWashoutSimulator, IFireSimAshCollectionBackend
    {
        private readonly FireSimStepCoordinator _step = new(1, 1);
        private FireSimChange _change;
        internal byte Removed = 1;
        public int Width => 1;
        public int Height => 1;
        public int Depth => 1;
        public void RegisterChange(FireSimChange change) => _step.RegisterChange(change);
        public GpuFireStepResult Tick() => _step.Tick(this);
        public IDisposable Subscribe(IFireSimListener listener) => _step.Subscribe(listener);
        public GpuFireStepResult? TryTickWithInput(FireSimChange input, Action commitInput) => _step.TryTickWithInput(this, input, commitInput);
        public GpuFireStepResult? TryWashOutAsh(FireSimAshWashoutInput input, Action<FireSimAshWashoutReceipt> commit) =>
            _step.TryWashOutAsh(this, input, commit);
        public void ResetDeltaCounter(uint tick) { }
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => _change = Assert.Single(changes);
        public void Simulate(uint tick) { }
        public CellDelta[] ReadDeltas(uint tick) => [];
        public void SwapBuffers(uint tick) { }
        public FireSimGpuChange ReadAppliedChange(int index)
        {
            var encoded = FireSimGpuProtocol.EncodeChange(_change);
            return new(encoded.CellIndex, encoded.SetMask,
                encoded.AddFields | ((uint)Removed << 27) | FireSimGpuProtocol.CollectionReceiptValidMask, 7);
        }
    }
}
