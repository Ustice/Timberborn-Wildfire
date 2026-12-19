using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Native fields are mostly dry. Each snapshot owns its values. An offset table
// can be shared until a new block needs a slot. Never retain past snapshots.
internal sealed class FieldReadings<T> where T : unmanaged
{
    private const int Shift = 3;
    private const int Width = 1 << Shift;
    private const int Mask = Width - 1;
    private int[]? _offsets;
    private bool _shared;
    private T[] _values;
    private int _used;
    private int _writes;
    internal bool HasWrites => _writes != 0;
    internal int Length { get; }

    // Full captures can reorder or overwrite entries during validation.
    internal FieldReadings(int length)
    {
        Length = length;
        _values = new T[length];
    }

    // A first trace of contamination or overflow should not allocate a
    // full second field. Leave room for 512 nearby samples before a flood.
    internal static FieldReadings<T> FirstTrace(int length) => new(length, (length + Mask) >> Shift);

    private FieldReadings(int length, int blocks)
    {
        Length = length;
        _offsets = new int[blocks];
        _used = Width;
        _values = new T[(1 + Math.Min(64, blocks)) * Width];
    }

    // A live refresh visits each slot once, possibly out of order. Offset
    // zero always refers to an untouched block of default readings.
    internal FieldReadings(FieldReadings<T> previous)
    {
        Length = previous.Length;
        // Keep dense snapshots flat. Full validation writes every slot, so
        // the first refresh also measures occupancy without an extra scan.
        if (previous._writes > Length / 2)
        {
            _values = new T[Length];
            return;
        }
        int blocks = (Length + Mask) >> Shift;
        // Keep an existing layout while at least half its reserved slots
        // carried data. The new values start at zero, including any blocks
        // that have dried out. Repack a thinning field on the next refresh.
        if (previous._offsets != null && previous._writes >= (previous._used - Width) / 2)
        {
            _offsets = previous._offsets;
            _used = previous._used;
            _shared = previous._shared = true;
        }
        else
        {
            _offsets = new int[blocks];
            _used = Width;
        }
        // Reserve a little space for advancing water. A newly flooded map
        // can grow to full capacity in one allocation, even after a drought.
        int estimate = previous._offsets is null ? Math.Min(blocks, Math.Max(1, previous._writes)) : previous._used / Width;
        _values = new T[(1 + Math.Min(blocks, estimate + estimate / 16)) * Width];
    }

    internal T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _offsets is null ? _values[index] : _values[_offsets[index >> Shift] + (index & Mask)];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            _writes++;
            if (_offsets is null)
            {
                _values[index] = value;
                return;
            }
            int block = index >> Shift;
            int start = _offsets[block];
            if (start == 0)
            {
                if (_used == _values.Length) Array.Resize(ref _values, (_offsets.Length + 1) * Width);
                if (_shared)
                {
                    _offsets = (int[])_offsets.Clone();
                    _shared = false;
                }
                _offsets[block] = start = _used;
                _used += Width;
            }
            _values[start + (index & Mask)] = value;
        }
    }

    // Skip only blocks without storage. Populated blocks can still have
    // dry or contaminated entries, which the caller must check individually.
    internal int NextStored(int index)
    {
        if (_offsets is null) return index;
        if (_used == Width) return Length;
        while (index < Length && _offsets[index >> Shift] == 0)
            index = (index | Mask) + 1;
        return Math.Min(index, Length);
    }
}
