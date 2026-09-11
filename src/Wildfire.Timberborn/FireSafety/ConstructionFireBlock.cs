using Timberborn.BlockingSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// One owner token; releasing wildfire never changes native player pause or another blocker.
internal sealed class ConstructionFireBlock
{
    private readonly BlockableObject _blockable;
    private bool _blocked;
    internal ConstructionFireBlock(BlockableObject blockable) => _blockable = blockable;
    internal bool Blocked => _blocked;

    internal void SetBlocked(bool blocked)
    {
        if (_blocked == blocked) return;
        _blocked = blocked; // Native callbacks occur after mutation; the caller's shared guard owns failures.
        if (blocked) _blockable.Block(this);
        else _blockable.Unblock(this);
    }

    internal static bool Dangerous(ushort cell) => PackedCell.BurningLevel(cell) > 0 || PackedCell.Heat(cell) >= 5;
}
