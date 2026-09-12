namespace Wildfire.Core;

public readonly record struct FireSimAshWashoutInput(int CellIndex, byte Requested);
public readonly record struct FireSimAshWashoutReceipt(int CellIndex, byte Requested, byte Removed, byte Contamination);

/// <summary>Receipted removal of settled clean or contaminated ash; native liquid contact belongs to the host.</summary>
public interface IFireSimAshWashoutSimulator : IFireSimStepInputSimulator
{
    /// <summary>
    /// Requested is 0..3. Removes up to that quantity unless the current cell is an active source.
    /// The receipt reports contamination before removal, after earlier queued inputs. A full removal
    /// also clears ash contamination. Admission, commit order and failure outcomes match other step inputs.
    /// </summary>
    GpuFireStepResult? TryWashOutAsh(FireSimAshWashoutInput input, Action<FireSimAshWashoutReceipt> commitWashout);
}
