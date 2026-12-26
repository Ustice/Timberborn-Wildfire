using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

/// <summary>One delivered batch only. Preserve full packed chains before selecting positive fuel loss.</summary>
internal sealed class TimberbornOwnedTransitionNormalizer
{
    // A single transition needs no separate history. CellDelta includes the
    // full physical key, so longer chains can share one batch-local set.
    private readonly Dictionary<(uint Target, uint Slot, int Cell), CellDelta> _latest = new();
    private HashSet<CellDelta>? _earlier;
    internal int ReplaySuppressedCount { get; private set; }

    internal bool Accept(CellDelta delta)
    {
        var key = (delta.TargetId, delta.SlotId, delta.CellIndex);
        if (_latest.TryAdd(key, delta)) return true;

        // A real cycle may repeat an identical loss after a gain. Continuity wins.
        var previous = _latest[key];
        if (delta.OldCell == previous.NewCell)
        {
            (_earlier ??= new()).Add(previous);
            _latest[key] = delta;
            return true;
        }
        if (delta == previous || _earlier?.Contains(delta) == true)
        {
            ReplaySuppressedCount++;
            return false;
        }
        throw new InvalidOperationException($"Discontinuous owned material transitions for {key}; batch rejected before consequences.");
    }
}
