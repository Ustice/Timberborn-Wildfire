using System.Reflection;
using Timberborn.TickSystem;

namespace Wildfire.Timberborn.Compatibility;

internal readonly record struct TimberbornWaterColumnState(int Floor, int Ceiling, float Depth,
    float Overflow, float Contamination)
{
    internal float Volume => Depth + Overflow;
}

/// <summary>Native-column writer using the TickOnlyArray edit gate, never a cached water map.</summary>
internal abstract class TimberbornWaterColumnTaint
{
    internal abstract TimberbornWaterColumnState Read(int index);
    internal abstract Action Prepare(int index, float contaminationVolume);
    internal abstract Action PrepareSaturating(int index, float contaminationVolume);

    internal static TimberbornWaterColumnTaint Create(object tickOnlyColumns)
    {
        var column = typeof(global::Timberborn.WaterSystem.IWaterService).Assembly
            .GetType("Timberborn.WaterSystem.WaterColumn", throwOnError: true)!;
        if (tickOnlyColumns.GetType() != typeof(TickOnlyArray<>).MakeGenericType(column))
            throw new NotSupportedException("Water taint requires the native authoritative column array.");
        return (TimberbornWaterColumnTaint)Activator.CreateInstance(typeof(Columns<>).MakeGenericType(column),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { tickOnlyColumns }, null)!;
    }

    // Closing this generic over the native internal struct keeps GetSpan's native timing check intact.
    // Reflection is limited to the verified native value fields, not the array's private backing store.
    private sealed class Columns<T> : TimberbornWaterColumnTaint where T : struct
    {
        private readonly TickOnlyArray<T> _columns;
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly FieldInfo _floor = Field("Floor", typeof(byte));
        private readonly FieldInfo _ceiling = Field("Ceiling", typeof(byte));
        private readonly FieldInfo _depth = Field("WaterDepth", typeof(float));
        private readonly FieldInfo _overflow = Field("Overflow", typeof(float));
        private readonly FieldInfo _contamination = Field("Contamination", typeof(float));

        public Columns(TickOnlyArray<T> columns) => _columns = columns;

        internal override TimberbornWaterColumnState Read(int index) => Describe(Current(index));

        internal override Action Prepare(int index, float contaminationVolume) => PrepareDose(index, contaminationVolume, false);
        internal override Action PrepareSaturating(int index, float contaminationVolume) => PrepareDose(index, contaminationVolume, true);

        private Action PrepareDose(int index, float contaminationVolume, bool saturate)
        {
            if (!float.IsFinite(contaminationVolume) || contaminationVolume <= 0)
                throw new ArgumentOutOfRangeException(nameof(contaminationVolume));
            T original = Current(index);
            var before = Describe(original);
            if (before.Depth <= 0 || (!saturate && contaminationVolume > before.Volume * (1 - before.Contamination)))
                throw new InvalidOperationException("Water column has insufficient clean volume for this contamination dose.");
            float after = before.Contamination + contaminationVolume / before.Volume;
            if (saturate) after = Math.Min(1f, after);
            if (!float.IsFinite(after) || after > 1 || after < before.Contamination ||
                (!saturate && after == before.Contamination))
                throw new InvalidOperationException("Contamination dose is outside the native column's representable range.");
            object changed = original;
            _contamination.SetValue(changed, after);
            T replacement = (T)changed;
            bool attempted = false;
            return () =>
            {
                if (attempted) throw new InvalidOperationException("Native water taint cannot be replayed.");
                attempted = true;
                if (!Current(index).Equals(original))
                    throw new InvalidOperationException("Native water column changed after taint preparation.");
                // The public native accessor enforces its edit gate even at the final write.
                _columns.GetSpan()[index] = replacement;
                if (!Current(index).Equals(replacement))
                    throw new InvalidOperationException("Native water column taint readback differs from its receipt.");
            };
        }

        private T Current(int index)
        {
            if (Environment.CurrentManagedThreadId != _thread)
                throw new InvalidOperationException("Native water taint requires its owning thread.");
            return _columns.GetSpan()[index];
        }

        private TimberbornWaterColumnState Describe(T column)
        {
            object boxed = column;
            var state = new TimberbornWaterColumnState((byte)_floor.GetValue(boxed)!, (byte)_ceiling.GetValue(boxed)!,
                (float)_depth.GetValue(boxed)!, (float)_overflow.GetValue(boxed)!, (float)_contamination.GetValue(boxed)!);
            if (state.Floor < 0 || state.Ceiling <= state.Floor || !float.IsFinite(state.Depth) || state.Depth < 0 ||
                !float.IsFinite(state.Overflow) || state.Overflow < 0 || !float.IsFinite(state.Volume) ||
                !float.IsFinite(state.Contamination) || state.Contamination is < 0 or > 1)
                throw new InvalidOperationException("Native water column contains unsupported state.");
            return state;
        }

        private static FieldInfo Field(string name, Type expected)
        {
            var field = typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.Public);
            if (field is null || field.DeclaringType != typeof(T) || field.FieldType != expected || field.IsInitOnly)
                throw new NotSupportedException($"Unsupported native water column field {name}.");
            return field;
        }
    }
}
