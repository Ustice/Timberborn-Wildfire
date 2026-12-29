using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Native fields are mostly dry. Each snapshot owns its values. An offset table
// can be shared until a new block needs a slot. Never retain past snapshots.
internal sealed class FieldReadings
{
    private const int Shift = 3;
    private const int Width = 1 << Shift;
    private const int Mask = Width - 1;
    private int[]? _offsets;
    private bool _shared;
    private float[] _values;
    private int _used;
    private int _writes;
    private readonly Packing? _packed;

    // Compare with the last fresh directory. One reading per block is normal
    // along a narrow shore. Falling activity or growing coverage, even when
    // spread over many steps, can leave a directory full of unused blocks.
    private readonly record struct Packing(int Writes, int Slots)
    {
        internal bool Fits(FieldReadings field)
        {
            int reserved = field.ReservedSlots;
            return reserved == 0 || (field._writes > Writes / 2 && reserved / 2 <= Slots);
        }
    }

    internal Layout NextLayout => new(this);
    internal int Length { get; }
    internal int ReservedSlots => _offsets is null ? Length : _used - Width;

    // Full captures can reorder or overwrite entries during validation.
    internal FieldReadings(int length)
    {
        Length = length;
        _values = new float[length];
    }

    // A refresh can defer allocating an optional field until the first
    // reading. The plan never retains the previous values or snapshot.
    internal readonly struct Layout
    {
        private readonly int[]? _offsets;
        private readonly int _used;
        private readonly int _length;
        private readonly int _capacity;
        private readonly Packing? _packed;

        internal Layout(FieldReadings previous) : this()
        {
            _length = previous.Length;
            if (previous._writes > _length / 2) return; // Dense, including a full capture.
            _used = Width;
            var packed = previous._packed ?? new Packing(previous._writes, previous.ReservedSlots);
            if (previous._offsets is not null && packed.Fits(previous))
            {
                _packed = packed;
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
        // 512 nearby samples.
        internal Layout(int length) : this()
        {
            _length = length;
            _used = Width;
            _capacity = (1 + Math.Min(64, (length + Mask) >> Shift)) * Width;
        }

        internal FieldReadings Allocate() => _used == 0 ? new(_length)
            : new(_length, _offsets, _used, _capacity, _packed);
    }

    // Offset zero always refers to an untouched block of default readings.
    private FieldReadings(int length, int[]? offsets, int used, int capacity, Packing? packed)
    {
        Length = length;
        _offsets = offsets ?? new int[(length + Mask) >> Shift];
        _shared = offsets is not null;
        _used = used;
        _packed = packed;
        _values = new float[capacity];
    }

    internal float this[int index]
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
                if (_used == _values.Length) Grow(_offsets.Length);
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

    private void Grow(int blocks)
    {
        // A few newly wet columns can exhaust the last capture's estimate.
        // Allow one intermediate buffer, at most 1/16 of a map plus the
        // zero block. Even a sudden full flood needs at most two resizes.
        int smallCapacity = (1 + blocks / 16) * Width;
        Array.Resize(ref _values, _used < smallCapacity ? smallCapacity : (blocks + 1) * Width);
    }

    // Look up each sparse block once per search, even along a mostly dry
    // shore. Both signs of zero are dry. Every positive film counts.
    internal int NextNonzero(int index)
    {
        if (_offsets is null)
        {
            while (index < Length && _values[index] == 0) index++;
            return index;
        }
        if (_used == Width) return Length;
        while (index < Length)
        {
            int start = _offsets[index >> Shift];
            int end = Math.Min((index | Mask) + 1, Length);
            if (start != 0)
            {
                for (int i = index; i < end; i++)
                    if (_values[start + (i & Mask)] != 0) return i;
            }
            index = end;
        }
        return Length;
    }
}
