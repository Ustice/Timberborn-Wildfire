namespace Wildfire.Timberborn.Visuals;

/// <summary>Keep dispatching until even a full-strength hidden plume has faded.
/// A stationary field proves zero targets, but says nothing about the preceding
/// smoothed buffer, including any restored effects or core flashes.</summary>
internal sealed class FireVisualActivity
{
    // WildfireSmoothing.compute bounds each residual by exp(-rate * dt).
    // After 18 time constants the upper bound is below 2e-8, well under
    // all append cutoffs even with the smoke gain. No GPU readback needed.
    private const double FadeBudget = 18;
    private readonly float _slowestDecay;
    private double _remaining;
    private uint? _emptyRestoreTick;

    internal FireVisualActivity(float slowestDecay) => _slowestDecay = slowestDecay;

    internal void Restore(uint tick, bool hasEffects)
    {
        _remaining = hasEffects ? FadeBudget : 0;
        _emptyRestoreTick = hasEffects ? null : tick;
    }

    internal bool ShouldRender(uint? publishedTick, bool stationary, bool flash, float deltaTime)
    {
        // Before the first step there is no stationary verdict. The restored
        // buffers prove emptiness only while that exact tick is still published.
        if (_emptyRestoreTick is uint tick && publishedTick == tick && !flash) return false;
        _emptyRestoreTick = null;
        if (!stationary || flash)
        {
            _remaining = FadeBudget;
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
