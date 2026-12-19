using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Soil moisture and water depth usually cover much more of the map than
// contamination or overflow. Size the extra readings independently. A full
// capture can revisit a slot when the site order changes, so it must also
// clear previously written values. Live captures write each slot at most once.
internal sealed class NativeFieldValues<T> where T : unmanaged
{
    private readonly FieldReadings<float> _levels;
    private readonly FieldReadings<T>.Layout _extraLayout;
    private FieldReadings<T>? _extras;

    internal NativeFieldValues(int length)
    {
        _levels = new(length);
        _extraLayout = new(length);
    }

    internal NativeFieldValues(NativeFieldValues<T> previous)
    {
        _levels = previous._levels.NextLayout.Allocate();
        _extraLayout = previous._extras?.NextLayout ?? new(Length);
    }

    internal int Length => _levels.Length;
    internal int NextStored(int index) => _levels.NextStored(index);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Level(int index) => _levels[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T Extra(int index) => _extras is null ? default : _extras[index];

    internal void Replace(int index, float level, T extra, bool hasExtra)
    {
        _levels[index] = level;
        if (hasExtra || _extras != null) (_extras ??= new(Length))[index] = extra;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Record(int index, float level, T extra, bool hasExtra)
    {
        if (BitConverter.SingleToInt32Bits(level) != 0) _levels[index] = level;
        if (hasExtra) (_extras ??= _extraLayout.Allocate())[index] = extra;
    }
}
