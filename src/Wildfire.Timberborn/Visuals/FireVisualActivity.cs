namespace Wildfire.Timberborn.Visuals;

/// <summary>Keep dispatching until even a full-strength hidden plume has faded.
/// A stationary field proves zero targets, but says nothing about the preceding
/// smoothed buffer, including any restored effects or core flashes.</summary>
internal sealed class FireVisualActivity
{
    private readonly float _slowestDecay;
    private double _remaining;

    internal FireVisualActivity(float slowestDecay) => _slowestDecay = slowestDecay;

    // WildfireSmoothing.compute bounds each residual by exp(-rate * dt).
    // After 18 time constants the upper bound is below 2e-8, well under
    // all append cutoffs even with the smoke gain. No GPU readback needed.
    internal void MarkActive() => _remaining = 18;

    internal bool ShouldRender(bool stationary, bool flash, float deltaTime)
    {
        if (!stationary || flash)
        {
            MarkActive();
            return true;
        }
        if (_remaining <= 0) return false;

        // Flames cap their elapsed time. A pause earns no fade progress.
        // Always render the last interval before suspending on the next frame.
        if (deltaTime > 0 && float.IsFinite(deltaTime))
            _remaining -= _slowestDecay * Math.Min(deltaTime, 1f / 30f);
        return true;
    }
}
