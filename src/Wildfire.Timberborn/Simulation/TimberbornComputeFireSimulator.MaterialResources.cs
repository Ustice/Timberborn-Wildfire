using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator : IFireSimMaterialResourceHandoffSimulator,
    IFireSimPackedMaterialHandoffBackend
{
    public bool IsSlotKnown(FireSimMaterialIdentity identity)
    {
        ThrowIfDisposed();
        return _step.IsSlotKnown(identity);
    }

    public bool TryGetMaterialArchive(FireSimMaterialIdentity identity, out FireSimMaterialArchive archive) =>
        _step.TryGetMaterialArchive(identity, out archive);

    public GpuFireStepResult? TryHandoffMaterial(FireSimMaterialHandoffBatch batch, Action<FireSimMaterialHandoffReceipt> commit)
    {
        ThrowIfDisposed();
#if WILDFIRE_VERIFY_PROJECTION
        var prediction = PredictRestForComparison();
        if (prediction is not null && FireSimRest.PreservesAsh(prediction.Before, batch))
        {
            if (commit is null) throw new ArgumentNullException(nameof(commit));
            FireSimMaterialHandoffReceipt? receipt = null;
            var result = _step.TryHandoffMaterial(this, batch, value => { receipt = value; commit(value); });
            if (result is { } step)
            {
                try { VerifyRestAgainstShader(prediction, step, receipt); }
                catch (Exception ex) { throw new FireSimStepInputException(FireSimStepInputOutcome.Committed, ex); }
            }
            return result;
        }
#endif
        return _step.TryHandoffMaterial(this, batch, commit);
    }

    int IFireSimMaterialHandoffBackend.MaterialHandoffCapacity => Grid.CellCount;
    void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int orderedCommandCount)
    {
        _step.InvalidateSettledField();
        ReserveStepCapacity(orderedCommandCount);
        _materialHandoff!.Upload(batch);
    }
    uint[] IFireSimPackedMaterialHandoffBackend.ReadMaterialHandoffRows(int requestCount) =>
        _materialHandoff!.ReadRows(requestCount);
    uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => _materialHandoff!.ReadHeader();
    uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count) => _materialHandoff!.ReadReceipts(count);

    public GpuFireStepResult? TryHandoffWithInput(FireSimMaterialHandoffBatch batch, FireSimChange input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action commitInput)
    {
        ThrowIfDisposed();
        return _step.TryHandoffWithInput(this, batch, input, commitMaterial, commitInput);
    }

    public GpuFireStepResult? TryHandoffWithAshCollection(FireSimMaterialHandoffBatch batch, FireSimAshCollectionInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshCollectionReceipt> commitCollection)
    {
        ThrowIfDisposed();
        return _step.TryHandoffWithAshCollection(this, batch, input, commitMaterial, commitCollection);
    }

    public GpuFireStepResult? TryHandoffWithAshWashout(FireSimMaterialHandoffBatch batch, FireSimAshWashoutInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshWashoutReceipt> commitWashout)
    {
        ThrowIfDisposed();
        return _step.TryHandoffWithAshWashout(this, batch, input, commitMaterial, commitWashout);
    }

    public FireSimAshApplicationStepResult? TryHandoffWithAshApplication(FireSimMaterialHandoffBatch batch, FireSimAshApplicationInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshApplicationReceipt> commitApplication)
    {
        ThrowIfDisposed();
        return _step.TryHandoffWithAshApplication(this, batch, input, commitMaterial, commitApplication);
    }
}
