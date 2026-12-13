using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

/// <summary>Separate ash removal from actual water pollution. Announce one location per plume.</summary>
internal sealed class AshRunoffWarning
{
    private const uint QuietTicks = 120;
    private int? _pending;
    internal uint? LastDoseTick { get; private set; }
    public AshRunoffWarning(uint? lastDose = null) => LastDoseTick = lastDose;

    public TimberbornAshWaterWashoutSummary Record(FireSimAshWashoutReceipt receipt, int candidates, float volume)
    {
        bool removed = receipt.Removed > 0;
        bool tainted = removed && receipt.Contamination > 0;
        bool increased = tainted && volume > 0;
        if (increased) _pending ??= receipt.CellIndex;
        return new(candidates, removed && !tainted ? 1 : 0, tainted ? 1 : 0,
            tainted ? 1 : 0, increased ? 1 : 0, removed ? 0 : 1);
    }

    public int? Complete(uint tick)
    {
        if (_pending is not { } cell) return null;
        _pending = null;
        bool recent = LastDoseTick is { } last && unchecked(tick - last) < QuietTicks;
        LastDoseTick = tick;
        return recent ? null : cell;
    }
}
