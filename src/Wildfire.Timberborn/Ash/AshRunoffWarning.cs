using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

/// <summary>Separate ash removal from actual water pollution. Announce one location per plume.</summary>
internal sealed class AshRunoffWarning
{
    private const uint QuietTicks = 120;
    private int? _pending;
    private uint? _lastDose;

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
        bool recent = _lastDose is { } last && unchecked(tick - last) < QuietTicks;
        _lastDose = tick;
        return recent ? null : cell;
    }
}
