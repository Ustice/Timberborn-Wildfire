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
    internal Layout NextLayout => new(this);
    internal int Length { get; }

    // Full captures can reorder or overwrite entries during validation.
    internal FieldReadings(int length)
    {
        Length = length;
        _values = new T[length];
    }

    // A refresh can defer allocating an optional field until the first
    // reading. The plan never retains the previous values or snapshot.
    internal readonly struct Layout
    {
        private readonly int[]? _offsets;
        private readonly int _used;
        private readonly int _length;
        private readonly int _capacity;

        internal Layout(FieldReadings<T> previous) : this()
        {
            _length = previous.Length;
            if (previous._writes > _length / 2) return; // Dense, including a full capture.
            // Share even an empty directory through a drought. Repack a
            // thinning field once fewer than half its reserved slots are wet.
            _used = Width;
            if (previous._offsets is not null && previous._writes >= (previous._used - Width) / 2)
            {
                _offsets = previous._offsets;
                previous._shared = true;
                _used = previous._used;
            }
            int blocks = (_length + Mask) >> Shift;
            // A dense field with few writes needs at most one block per
            // write. For an existing sparse layout keep one step of slack
            // so a briefly dry bank can refill without a map-sized resize.
            int estimate = previous._offsets is null ? Math.Max(1, previous._writes) : previous._used / Width;
            _capacity = (1 + Math.Min(blocks, estimate + estimate / 16)) * Width;
        }

        // On the first trace of contamination or overflow leave room for
        // 512 nearby samples. A flood can grow to full size in one resize.
        internal Layout(int length) : this()
        {
            _length = length;
            _used = Width;
            _capacity = (1 + Math.Min(64, (length + Mask) >> Shift)) * Width;
        }

        internal FieldReadings<T> Allocate() => _used == 0 ? new(_length)
            : new(_length, _offsets, _used, _capacity);
    }

    // Offset zero always refers to an untouched block of default readings.
    private FieldReadings(int length, int[]? offsets, int used, int capacity)
    {
        Length = length;
        _offsets = offsets ?? new int[(length + Mask) >> Shift];
        _shared = offsets is not null;
        _used = used;
        _values = new T[capacity];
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
