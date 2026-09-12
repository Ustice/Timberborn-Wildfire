namespace Wildfire.Core;

/// <summary>One acknowledged material transition and one paid resource input share a single simulation step.</summary>
public interface IFireSimMaterialResourceHandoffSimulator : IFireSimMaterialHandoffSimulator
{
    GpuFireStepResult? TryHandoffWithInput(FireSimMaterialHandoffBatch batch, FireSimChange input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action commitInput);
    GpuFireStepResult? TryHandoffWithAshCollection(FireSimMaterialHandoffBatch batch, FireSimAshCollectionInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshCollectionReceipt> commitCollection);
    GpuFireStepResult? TryHandoffWithAshWashout(FireSimMaterialHandoffBatch batch, FireSimAshWashoutInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshWashoutReceipt> commitWashout);
    FireSimAshApplicationStepResult? TryHandoffWithAshApplication(FireSimMaterialHandoffBatch batch, FireSimAshApplicationInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshApplicationReceipt> commitApplication);
}
