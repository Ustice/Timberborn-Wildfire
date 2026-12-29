using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// An offer belongs to a workplace. A place in the crew belongs to one
// worker until Timberborn releases the trip, even on the empty walk home.
internal sealed class BrigadeAssignments
{
    private readonly Dictionary<BorrowedDutyExecutor, FireBellStation> _bells = new();
    private readonly List<BorrowedDutyExecutor> _departed = new();

    // Let the panel follow trips without exposing the mutable dictionary.
    public Dictionary<BorrowedDutyExecutor, FireBellStation>.Enumerator GetEnumerator() => _bells.GetEnumerator();

    internal bool Contains(BorrowedDutyExecutor actor) => _bells.ContainsKey(actor);

    internal bool BelongsTo(BorrowedDutyExecutor actor, FireBellStation bell) =>
        _bells.TryGetValue(actor, out var assigned) && ReferenceEquals(assigned, bell);

    internal int CountAt(FireBellStation bell)
    {
        int count = 0;
        // Native arbitration can start a deposit without an idle frame.
        // Keep the turnback visible, but release the place just as on load.
        // A launch still counts before its executor starts.
        foreach (var (actor, assigned) in _bells)
            if (ReferenceEquals(assigned, bell) && !actor.RecoveringWater) count++;
        return count;
    }

    // Post-initialization and the first worker tick may both ask for
    // the same place. The original worker can rejoin a full crew.
    internal bool CanRejoin(BorrowedDutyExecutor actor, FireBellStation bell) =>
        _bells.TryGetValue(actor, out var prior)
            ? ReferenceEquals(prior, bell)
            : CountAt(bell) < FireBellStation.BrigadeLimit;

    internal bool TryRejoin(BorrowedDutyExecutor actor, FireBellStation bell)
    {
        if (!CanRejoin(actor, bell)) return false;
        _bells.TryAdd(actor, bell);
        return true;
    }

    // Count the runner before native callbacks can ask for another offer.
    // Refusal and exceptions both leave the place free for a coworker.
    internal bool TryLaunch(BorrowedDutyExecutor actor, FireBellStation bell, Workplace workplace, BorrowedWaterTrip trip)
    {
        if (CountAt(bell) >= FireBellStation.BrigadeLimit || !_bells.TryAdd(actor, bell)) return false;
        bool launched = false;
        try
        {
            launched = actor.TryLaunchWater(workplace, trip);
            return launched;
        }
        finally
        {
            if (!launched) _bells.Remove(actor);
        }
    }

    internal void Refresh(FireSafetyField field)
    {
        // RequestCancel marks a trip. Drop it only after it ends. Defer
        // removals so we can walk the live crew without a snapshot per frame.
        foreach (var (actor, bell) in _bells)
        {
            if (!actor || actor.Phase == BorrowedDutyPhase.Idle) _departed.Add(actor);
            else if (actor.RecoveringWater) continue;
            else if (actor.Rejoining)
            {
                if (!actor.NativeExecutionOwned) _departed.Add(actor);
            }
            else if (!bell || !bell.HasKeeper || !field.Ready) actor.RequestCancel();
        }
        foreach (var actor in _departed) _bells.Remove(actor);
        _departed.Clear();
    }

    internal void Clear()
    {
        _bells.Clear();
        _departed.Clear();
    }
}
