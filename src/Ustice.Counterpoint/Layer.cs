namespace Ustice.Counterpoint;

/// <summary>One stereo loop. Fade times are frames for a unit change in gain.</summary>
#if !COUNTERPOINT_EMBEDDED
public
#endif
sealed class Layer
{
    internal readonly float[] Samples;
    internal readonly float Step, EndingStep;
    internal readonly bool RestartOnEntry, PlayDuringIntro;
    internal readonly float[]? EndingAccent;

    public Layer(float[] samples, int fadeFrames, bool restartOnEntry = false,
        bool playDuringIntro = false, float[]? endingAccent = null, int? endingFadeFrames = null)
    {
        if (fadeFrames <= 0) throw new ArgumentOutOfRangeException(nameof(fadeFrames));
        if (endingFadeFrames <= 0) throw new ArgumentOutOfRangeException(nameof(endingFadeFrames));
        Samples = samples ?? throw new ArgumentNullException(nameof(samples));
        Step = 1f / fadeFrames;
        EndingStep = 1f / (endingFadeFrames ?? fadeFrames);
        RestartOnEntry = restartOnEntry;
        PlayDuringIntro = playDuringIntro;
        EndingAccent = endingAccent;
    }
}
