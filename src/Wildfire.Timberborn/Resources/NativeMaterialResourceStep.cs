using Wildfire.Core;

namespace Wildfire.Timberborn.Resources;

// Adapts one pending material batch to the existing four resource producers. Their
// original transaction and receipt callbacks still own every native resource commit.
internal sealed class NativeMaterialResourceStep : IFireSimAshCollectionSimulator,
    IFireSimAshWashoutSimulator, IFireSimAshApplicationSimulator
{
    private readonly IFireSimMaterialResourceHandoffSimulator _simulator;
    private readonly FireSimMaterialHandoffBatch _batch;
    private readonly Action<FireSimMaterialHandoffReceipt> _commitMaterial;
    internal NativeMaterialResourceStep(IFireSimMaterialResourceHandoffSimulator simulator,
        FireSimMaterialHandoffBatch batch, Action<FireSimMaterialHandoffReceipt> commitMaterial)
    { _simulator = simulator; _batch = batch; _commitMaterial = commitMaterial; }

    public int Width => _simulator.Width;
    public int Height => _simulator.Height;
    public int Depth => _simulator.Depth;
    public GpuFireStepResult? TryTickWithInput(FireSimChange input, Action commitInput) =>
        _simulator.TryHandoffWithInput(_batch, input, _commitMaterial, commitInput);
    public GpuFireStepResult? TryCollectAsh(FireSimAshCollectionInput input, Action<FireSimAshCollectionReceipt> commit) =>
        _simulator.TryHandoffWithAshCollection(_batch, input, _commitMaterial, commit);
    public GpuFireStepResult? TryWashOutAsh(FireSimAshWashoutInput input, Action<FireSimAshWashoutReceipt> commit) =>
        _simulator.TryHandoffWithAshWashout(_batch, input, _commitMaterial, commit);
    public FireSimAshApplicationStepResult? TryApplyCleanAsh(FireSimAshApplicationInput input, Action<FireSimAshApplicationReceipt> commit) =>
        _simulator.TryHandoffWithAshApplication(_batch, input, _commitMaterial, commit);

    public GpuFireStepResult Tick() => throw new NotSupportedException("Material-only dispatch uses its nullable guarded handoff entry.");
    public void RegisterChange(FireSimChange change) => throw new NotSupportedException("This adapter owns one material/resource admission only.");
    public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException("Subscribe to the actual simulator.");
}
