using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator : IFireSimMaterialResourceHandoffSimulator
{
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
