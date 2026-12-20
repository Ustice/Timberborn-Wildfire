namespace Wildfire.Timberborn.Runtime;

// The first offer can claim a shared parcel of smoke. Finished-state callbacks
// may arrive in a different order on reload, so rotate from saved identities
// and the saved fire tick. Only construction and removal change the roster.
internal sealed class AirResponseOrder<T> where T : class
{
    private readonly SortedList<Guid, T> _devices = new();

    internal int Count => _devices.Count;
    internal void Register(Guid id, T device) => _devices[id] = device;

    internal void Remove(Guid id, T device)
    {
        if (_devices.TryGetValue(id, out var current) && ReferenceEquals(current, device))
            _devices.Remove(id);
    }

    internal T At(uint tick, int offset)
    {
        int first = (int)(tick % (uint)Count);
        return _devices.Values[(first + offset) % Count];
    }
}
