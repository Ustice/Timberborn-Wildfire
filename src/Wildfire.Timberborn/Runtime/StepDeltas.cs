using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

internal static class StepDeltas
{
    // The compute backend returns a completed array. Read it synchronously
    // before invoking any sink. Snapshot other implementations at the boundary.
    internal static ReadOnlySpan<CellDelta> ReadDeltas(this GpuFireStepResult step) =>
        step.Deltas is CellDelta[] cells ? cells : step.Deltas.ToArray();
}
