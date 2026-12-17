using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private FireFieldObservation? _ashGrowthField;
    private TimberbornAshGrowthObservation? _ashGrowthObservation;

    // Only a coordinator-owned immutable plane proves the same deposits across revisions.
    // The native growth tick still finds the current growables and applies elapsed time.
    private void RefreshAshGrowthField(TimberbornFireSystem system, FireFieldObservation current)
    {
        if (_ashGrowthField is { } previous && ReferenceEquals(system, _fireObservedSystem) &&
            current.TransportFields is PublishedPlane<uint> && ReferenceEquals(previous.TransportFields, current.TransportFields) &&
            current.Width == previous.Width && current.Height == previous.Height && current.Depth == previous.Depth &&
            current.Cells.Count == previous.Cells.Count)
        {
            _ashGrowthField = current;
            return;
        }
        _ashGrowthField = null;
        _ashGrowthObservation = null;
    }

    // Called inside the late ticker's existing CaptureAtRest; never derives readiness from restored ash entries.
    internal TimberbornAshGrowthObservation? ReadAshGrowthObservation()
    {
        if (!IsWildfireEnabled() || !TryObserveFireField(out var field)) return null;
        if (!ReferenceEquals(field, _ashGrowthField))
        {
            var grid = new FireGrid(field.Width, field.Height, field.Depth);
            long count = checked((long)grid.Width * grid.Height * grid.Depth);
            if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0 || count > int.MaxValue ||
                field.Cells.Count != count || field.TransportFields.Count != count)
                throw new InvalidOperationException("Ash growth requires complete current-world field observations.");
            var requests = new List<TimberbornAshGrowthBonusRequest>();
            var transport = field.TransportFields is PublishedPlane<uint> plane ? plane.Span : default;
            for (int cell = 0; cell < count; cell++)
            {
                uint packed = transport.IsEmpty ? field.TransportFields[cell] : transport[cell];
                if (packed == 0) continue;
                var state = WildfireTransportFieldState.Unpack(packed);
                if (state.Ash > TimberbornAshFieldService.MaxStrength)
                    throw new InvalidOperationException("Current ash strength exceeds the simulator application range.");
                if (state.Ash == 0 || state.AshContamination != 0) continue;
                requests.Add(new(cell, TimberbornAshFieldEntry.CleanGrowthMultiplier(state.Ash),
                    WildfireAshQuality.Fertile, state.Ash));
            }
            // Lists/readers/settings are adapter boundaries. Recheck authority before publishing derived data.
            if (!IsWildfireEnabled() || !FieldWorldReady() || !ReferenceEquals(field, _fireObservation) ||
                !ReferenceEquals(_fireObservedSystem, _fireSystem) || _fireObservedRevision != _resources.FieldRevision)
                return null;
            _ashGrowthObservation = new(grid, requests);
            _ashGrowthField = field;
        }
        return _ashGrowthObservation;
    }
}
