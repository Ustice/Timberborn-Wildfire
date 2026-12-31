namespace Wildfire.Core;

// The host can reuse its sampling span immediately. Each pending offer
// needs its own copy until staging finishes. Keep only plain field values
// between steps, never a device or its commit callback.
internal sealed class AirSamples<T> where T : unmanaged
{
    private readonly List<T[]> _rows = new();

    internal T[] Copy(int slot, ReadOnlySpan<T> cells)
    {
        // Flooding or a new obstruction can shorten a fan's reach. Never
        // expose the previous outlet to staging or to crossing detection.
        if (slot == _rows.Count) _rows.Add(cells.ToArray());
        else if (_rows[slot].Length != cells.Length) _rows[slot] = cells.ToArray();
        else cells.CopyTo(_rows[slot]);
        return _rows[slot];
    }
}
