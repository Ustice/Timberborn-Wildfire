using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Native fields are mostly dry. Each snapshot owns its arrays and may
// outlive any later read. Only capacity estimates pass between snapshots.
internal sealed class FieldReadings<T> where T : unmanaged
{
    private const int Shift = 3;
    private const int Width = 1 << Shift;
    private const int Mask = Width - 1;
    private readonly int[]? _offsets;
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
        _offsets = new int[blocks];
        _used = Width;
        // Reserve a little space for advancing water. A newly flooded map
        // can grow to full capacity in one allocation, even after a drought.
        int estimate = previous._offsets is null ? blocks : previous._used / Width;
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
            ref int start = ref _offsets[index >> Shift];
            if (start == 0)
            {
                if (_used == _values.Length) Array.Resize(ref _values, (_offsets.Length + 1) * Width);
                start = _used;
                _used += Width;
            }
            _values[start + (index & Mask)] = value;
        }
    }

    // Skip only blocks with no readings. Populated blocks can still have
    // dry or contaminated entries, which the caller must check individually.
    internal int NextStored(int index)
    {
        if (_offsets is null) return index;
        while (index < Length && _offsets[index >> Shift] == 0)
            index = (index | Mask) + 1;
        return Math.Min(index, Length);
    }
}
