#nullable enable
using Timberborn.WorkSystem;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Temporary ordering for an explicit donor; restores the prior neighbors when disarmed.</summary>
internal sealed class BorrowedDutyWorkplaceOrder
{
    private List<WorkplaceBehavior>? _list;
    private WorkplaceBehavior? _previous;
    private WorkplaceBehavior? _next;
    internal void Update(Workplace workplace, WorkplaceBehavior offer, bool armed)
    {
        if (!armed) { Restore(offer); return; }
        var list = TimberbornWorkplaceList.Mutable(workplace);
        if (list.Count == 0) return; // Native PostLoadEntity has not populated the list yet.
        if (ReferenceEquals(_list, list) && ReferenceEquals(list[0], offer)) return;
        Restore(offer);
        int index = list.IndexOf(offer);
        if (index < 0) throw new InvalidOperationException("Borrowed duty offer is not registered at its donor.");
        if (index == 0) return;
        _previous = list[index - 1]; _next = index + 1 < list.Count ? list[index + 1] : null;
        _list = list;
        list.RemoveAt(index); list.Insert(0, offer);
    }
    private void Restore(WorkplaceBehavior offer)
    {
        var list = _list;
        if (list is null) return;
        _list = null;
        if (!list.Remove(offer)) return;
        int next = _next is null ? -1 : list.IndexOf(_next);
        int previous = _previous is null ? -1 : list.IndexOf(_previous);
        list.Insert(next >= 0 ? next : previous >= 0 ? previous + 1 : list.Count, offer);
        _previous = null; _next = null;
    }
}
