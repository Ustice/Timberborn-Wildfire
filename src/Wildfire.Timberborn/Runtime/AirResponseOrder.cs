namespace Wildfire.Timberborn.Runtime;

// Finished-state callbacks can arrive in a different order on reload.
// Offer devices in saved identity order. Core rotates overlapping offers.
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

    internal T At(int offset) => _devices.Values[offset];
}
