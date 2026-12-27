using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Mapping;

// Moisture or depth determines the occupied sites. Contamination and overflow
// have independent coverage. Even a badwater river may have no overflow.
internal sealed class NativeFieldValues
{
    private readonly FieldReadings _levels;
    private readonly FieldReadings.Layout _contaminationLayout;
    private readonly FieldReadings.Layout _overflowLayout;
    private FieldReadings? _contamination;
    private FieldReadings? _overflow;

    internal NativeFieldValues(int length)
    {
        _levels = new(length);
        _contaminationLayout = _overflowLayout = new(length);
    }

    internal NativeFieldValues(NativeFieldValues previous)
    {
        _levels = previous._levels.NextLayout.Allocate();
        _contaminationLayout = previous._contamination?.NextLayout ?? new(Length);
        _overflowLayout = previous._overflow?.NextLayout ?? new(Length);
    }

    internal int Length => _levels.Length;
    internal int NextWet(int index) => _levels.NextNonzero(index);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Level(int index) => _levels[index];

    internal float Contamination(int index) => _contamination is null ? 0 : _contamination[index];
    internal float Overflow(int index) => _overflow is null ? 0 : _overflow[index];

    // Full captures can revisit a slot when the site order changes.
    internal void Replace(int index, float level, float contamination, float overflow = 0)
    {
        _levels[index] = level;
        if (_contamination is not null || BitConverter.SingleToInt32Bits(contamination) != 0)
            (_contamination ??= new(Length))[index] = contamination;
        if (_overflow is not null || BitConverter.SingleToInt32Bits(overflow) != 0)
            (_overflow ??= new(Length))[index] = overflow;
    }

    // Live captures visit each slot once. Preserve even negative zero.
    internal void Record(int index, float level, float contamination, float overflow = 0)
    {
        if (BitConverter.SingleToInt32Bits(level) != 0) _levels[index] = level;
        if (BitConverter.SingleToInt32Bits(contamination) != 0)
            (_contamination ??= _contaminationLayout.Allocate())[index] = contamination;
        if (BitConverter.SingleToInt32Bits(overflow) != 0)
            (_overflow ??= _overflowLayout.Allocate())[index] = overflow;
    }
}
