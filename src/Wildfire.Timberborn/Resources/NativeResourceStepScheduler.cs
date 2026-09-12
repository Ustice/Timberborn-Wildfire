using Wildfire.Core;

namespace Wildfire.Timberborn.Resources;

public readonly record struct NativeResourceAttempt(bool Prepared, GpuFireStepResult? Result);
public enum NativeResourceProducerKind { Water, AshCollection, FertilizerApplication, AshWashout }

/// <summary>Completed admissions rotate across resource kinds. A prepared full batch runs one ordinary step.</summary>
public sealed class NativeResourceStepScheduler
{
    private const int KindCount = 4;
    private NativeResourceProducerKind _next;
    public GpuFireStepResult Tick(Func<NativeResourceProducerKind, NativeResourceAttempt> attempt, Func<GpuFireStepResult> ordinaryTick) =>
        TryTick(attempt, () => ordinaryTick())!.Value;

    internal GpuFireStepResult? TryTick(Func<NativeResourceProducerKind, NativeResourceAttempt> attempt, Func<GpuFireStepResult?> ordinaryTick)
    {
        for (int offset = 0; offset < KindCount; offset++)
        {
            var kind = (NativeResourceProducerKind)(((int)_next + offset) % KindCount);
            var result = attempt(kind);
            if (result.Prepared) return result.Result ?? ordinaryTick();
        }
        return ordinaryTick();
    }
    public void Completed(NativeResourceProducerKind kind) => _next = (NativeResourceProducerKind)(((int)kind + 1) % KindCount);
    public void ResetForWorldLoad() => _next = NativeResourceProducerKind.Water;
}
