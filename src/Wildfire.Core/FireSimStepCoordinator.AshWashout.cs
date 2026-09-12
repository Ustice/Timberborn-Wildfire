namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    public GpuFireStepResult? TryWashOutAsh(IFireSimAshCollectionBackend backend, FireSimAshWashoutInput input,
        Action<FireSimAshWashoutReceipt> commitWashout)
    {
        if (input.CellIndex < 0 || input.CellIndex >= _cellCount)
            throw new ArgumentOutOfRangeException(nameof(input), "Ash washout must address a cell in this grid.");
        if (commitWashout is null) throw new ArgumentNullException(nameof(commitWashout));
        var change = new FireSimChange(input.CellIndex, WashOutAsh: input.Requested);
        FireSimGpuProtocol.EncodeChange(change);
        return TryTickWithInputCore(backend, change, () => commitWashout(
            FireSimGpuProtocol.DecodeWashoutReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }
}
