using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Native fields are mostly dry. Each snapshot owns its values. A directory
// can be shared until a new block needs a slot. Never retain past snapshots.
internal sealed class FieldReadings
{
    // Four floats per block keep scattered banks compact. Each directory entry
    // stores a block number, with zero reserved for dry sites. Widen blocks on
    // large stacked fields so even a full flood fits in the same directory.
    private static int BlockShift(int length)
    {
        int shift = 2;
        while (length > ((long)ushort.MaxValue << shift)) shift++;
        return shift;
    }

    private readonly int _shift;
    private int Width => 1 << _shift;
    private int Mask => Width - 1;
    private int BlockCount => (Length + Mask) >> _shift;
    private ushort[]? _directory;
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
    internal int ReservedSlots => _directory is null ? Length : _used - Width;

    // Full captures can reorder or overwrite entries during validation.
    internal FieldReadings(int length)
    {
        Length = length;
        _shift = BlockShift(length);
        _values = new float[length];
    }

    // A refresh can defer allocating an optional field until the first
    // reading. The plan never retains the previous values or snapshot.
    internal readonly struct Layout
    {
        private readonly ushort[]? _directory;
        private readonly int _used;
        private readonly int _length;
        private readonly int _capacity;
        private readonly Packing? _packed;

        internal Layout(FieldReadings previous) : this()
        {
            _length = previous.Length;
            if (previous._writes > _length / 2) return; // Most sites are occupied.
            int width = previous.Width;
            _used = width;
            var packed = previous._packed ?? new Packing(previous._writes, previous.ReservedSlots);
            if (previous._directory is not null && packed.Fits(previous))
            {
                _packed = packed;
                _directory = previous._directory;
                previous._shared = true;
                _used = previous._used;
            }
            int blocks = previous.BlockCount;
            // A dense field with few writes needs at most one block per
            // write. For an existing sparse layout keep one step of slack
            // so a briefly dry bank can refill without a map-sized resize.
            int estimate = previous._directory is null ? Math.Max(1, previous._writes) : previous._used >> previous._shift;
            _capacity = (1 + Math.Min(blocks, estimate + estimate / 16)) * width;
        }

        // On the first trace of contamination or overflow leave room for
        // 512 nearby samples.
        internal Layout(int length) : this()
        {
            _length = length;
            int shift = BlockShift(length);
            int width = 1 << shift;
            _used = width;
            int blocks = (Math.Min(512, length) + width - 1) >> shift;
            _capacity = (1 + blocks) * width;
        }

        internal FieldReadings Allocate() => _used == 0 ? new(_length)
            : new(_length, _directory, _used, _capacity, _packed);
    }

    private FieldReadings(int length, ushort[]? directory, int used, int capacity, Packing? packed)
    {
        Length = length;
        _shift = BlockShift(length);
        _directory = directory ?? new ushort[BlockCount];
        _shared = directory is not null;
        _used = used;
        _packed = packed;
        _values = new float[capacity];
    }

    internal float this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _directory is null ? _values[index] : _values[(_directory[index >> _shift] << _shift) + (index & Mask)];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            if (_directory is null)
            {
                // Full captures can revisit sites while sorting. Size the first
                // refresh from the final contents, including negative zero.
                if (BitConverter.SingleToInt32Bits(_values[index]) != 0) _writes--;
                if (BitConverter.SingleToInt32Bits(value) != 0) _writes++;
                _values[index] = value;
                return;
            }
            // Sparse refreshes only write occupied sites, once each.
            _writes++;
            int slot = index >> _shift;
            int start = _directory[slot] << _shift;
            if (start == 0)
            {
                if (_used == _values.Length) Grow(_directory.Length);
                if (_shared)
                {
                    _directory = (ushort[])_directory.Clone();
                    _shared = false;
                }
                start = _used;
                _directory[slot] = checked((ushort)(start >> _shift));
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
        if (_directory is null)
        {
            while (index < Length && _values[index] == 0) index++;
            return index;
        }
        if (_used == Width) return Length;
        while (index < Length)
        {
            int block = _directory[index >> _shift];
            if (block == 0)
            {
                index = (index | Mask) + 1;
                continue;
            }
            int start = block << _shift;
            do
            {
                if (_values[start + (index & Mask)] != 0) return index;
                index++;
            }
            while ((index & Mask) != 0 && index < Length);
        }
        return Length;
    }
}
