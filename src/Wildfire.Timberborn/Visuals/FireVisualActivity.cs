namespace Wildfire.Timberborn.Visuals;

/// <summary>Keep dispatching until even a full-strength hidden plume has faded.
/// A stationary field proves zero targets, but says nothing about the preceding
/// smoothed buffer, including any restored effects or core flashes.</summary>
internal sealed class FireVisualActivity
{
    // At five time constants even smoke's 1.35 gain leaves less than
    // 0.01, below the 0.015 draw threshold. The last smoothing pass can
    // then clear invisible cloud history. Flame time is capped by the
    // shader, so allow its full 18 time constants (residual below 2e-8).
    private static readonly double FadeSeconds = Math.Max(
        5d / FireEffectTuning.SlowestDecay, 18d / FireEffectTuning.FireDownSpeed);
    private double _remaining;
    private uint? _emptyRestoreTick;

    internal void Restore(uint tick, bool hasEffects)
    {
        _remaining = hasEffects ? FadeSeconds : 0;
        _emptyRestoreTick = hasEffects ? null : tick;
    }

    internal float? SmoothingDelta(uint? publishedTick, bool stationary, bool flash, float deltaTime)
    {
        // Before the first step there is no stationary verdict. The restored
        // buffers prove emptiness only while that exact tick is still published.
        if (_emptyRestoreTick is uint tick && publishedTick == tick && !flash) return null;
        _emptyRestoreTick = null;
        if (!float.IsFinite(deltaTime) || deltaTime < 0) deltaTime = 0;
        if (!stationary || flash)
        {
            _remaining = FadeSeconds;
            return deltaTime;
        }
        if (_remaining <= 0) return null;

        _remaining -= Math.Min(deltaTime, 1f / 30f);
        if (_remaining > 0) return deltaTime;

        // Only the visual kernel receives this interval. Saturate the
        // zero-target lerp for smoke, contamination and steam together.
        return 2f / FireEffectTuning.SlowestDecay;
    }
}
