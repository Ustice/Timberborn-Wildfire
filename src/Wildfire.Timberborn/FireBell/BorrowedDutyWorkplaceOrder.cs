using Timberborn.WorkSystem;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Give the bell first refusal only while a workplace has an open offer.</summary>
internal sealed class BorrowedDutyWorkplaceOrder
{
    private Promotion? _active;

    internal void Update(Workplace workplace, WorkplaceBehavior offer, bool armed)
    {
        if (!armed)
        {
            Restore();
            return;
        }

        var jobs = TimberbornWorkplaceList.Mutable(workplace);
        if (jobs.Count == 0) return; // Timberborn populates the list in PostLoadEntity.
        if (_active is { } active && active.StillFirst(jobs, offer)) return;

        Restore();
        int index = jobs.IndexOf(offer);
        if (index < 0) throw new InvalidOperationException("Borrowed duty offer is not registered at its donor.");
        if (index == 0) return; // Already first without our intervention.

        _active = new Promotion(jobs, offer, jobs[index - 1], index + 1 < jobs.Count ? jobs[index + 1] : null);
        jobs.RemoveAt(index);
        jobs.Insert(0, offer);
    }

    internal void Restore()
    {
        if (_active is not { } active) return;
        _active = null;
        active.Restore();
    }

    // Other jobs may come and go during an alarm. Restore relative to the
    // surviving neighbors without undoing changes to the rest of the list.
    private readonly record struct Promotion(List<WorkplaceBehavior> Jobs, WorkplaceBehavior Offer,
        WorkplaceBehavior Previous, WorkplaceBehavior? Next)
    {
        internal bool StillFirst(List<WorkplaceBehavior> jobs, WorkplaceBehavior offer) =>
            ReferenceEquals(Jobs, jobs) && ReferenceEquals(Offer, offer) && ReferenceEquals(jobs[0], offer);

        internal void Restore()
        {
            if (Jobs.Remove(Offer)) Jobs.Insert(ReturnIndex(), Offer);
        }

        private int ReturnIndex()
        {
            int next = Next is null ? -1 : Jobs.IndexOf(Next);
            if (next >= 0) return next;
            int previous = Jobs.IndexOf(Previous);
            return previous >= 0 ? previous + 1 : Jobs.Count;
        }
    }
}
