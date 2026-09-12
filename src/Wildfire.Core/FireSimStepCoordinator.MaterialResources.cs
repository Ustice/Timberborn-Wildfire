namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    public GpuFireStepResult? TryHandoffWithInput(IFireSimMaterialHandoffBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimChange input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action commitInput)
    {
        RejectUnacknowledgedInput(input);
        ValidateResourceInput(input, commitInput);
        return TryHandoffCore(backend, batch, commitMaterial, input, commitInput);
    }

    public GpuFireStepResult? TryHandoffWithAshCollection<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshCollectionInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshCollectionReceipt> commitCollection)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = new FireSimChange(input.CellIndex, CollectCleanAsh: input.Requested);
        ValidateResourceInput(change, commitCollection);
        return TryHandoffCore(backend, batch, commitMaterial, change, () => commitCollection(
            FireSimGpuProtocol.DecodeCollectionReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }

    public GpuFireStepResult? TryHandoffWithAshWashout<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshWashoutInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshWashoutReceipt> commitWashout)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = new FireSimChange(input.CellIndex, WashOutAsh: input.Requested);
        ValidateResourceInput(change, commitWashout);
        return TryHandoffCore(backend, batch, commitMaterial, change, () => commitWashout(
            FireSimGpuProtocol.DecodeWashoutReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }

    public FireSimAshApplicationStepResult? TryHandoffWithAshApplication<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshApplicationInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshApplicationReceipt> commitApplication)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = new FireSimChange(input.CellIndex, ApplyCleanAshLimit: input.Limit);
        ValidateResourceInput(change, commitApplication);
        FireSimAshApplicationReceipt receipt = default;
        var step = TryHandoffCore(backend, batch, commitMaterial, change, () =>
        {
            receipt = FireSimGpuProtocol.DecodeApplicationReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input);
            if (receipt.Outcome == FireSimAshApplicationOutcome.Applied) commitApplication(receipt);
        });
        return step.HasValue ? new FireSimAshApplicationStepResult(step.Value, receipt) : null;
    }

    private void ValidateResourceInput(FireSimChange change, Delegate commit)
    {
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if (change.CellIndex < 0 || change.CellIndex >= _cellCount)
            throw new ArgumentOutOfRangeException(nameof(change), "Resource input must address a cell in this grid.");
        FireSimGpuProtocol.EncodeChange(change);
    }
}
