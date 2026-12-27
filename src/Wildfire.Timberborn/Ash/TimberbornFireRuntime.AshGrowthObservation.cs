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
            current.TransportFields is PublishedPlane<uint> or PublishedPages<uint> &&
            ReferenceEquals(previous.TransportFields, current.TransportFields) &&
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
        if (ReferenceEquals(field, _ashGrowthField)) return _ashGrowthObservation;

        var observation = TimberbornAshGrowthObservation.Capture(field);
        // A reader can change the world or settings during capture.
        if (!IsWildfireEnabled() || !FieldWorldReady() || !ReferenceEquals(field, _fireObservation) ||
            !ReferenceEquals(_fireObservedSystem, _fireSystem) || _fireObservedRevision != _resources.FieldRevision)
            return null;
        _ashGrowthObservation = observation;
        _ashGrowthField = field;
        return _ashGrowthObservation;
    }
}
