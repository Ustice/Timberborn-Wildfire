namespace Ustice.Counterpoint;

/// <summary>Fade durations in stereo frames. The mixer copies these settings at construction.</summary>
#if !COUNTERPOINT_EMBEDDED
public
#endif
sealed class Fades
{
    public int? Transition { get; set; }
    public int? IntoEnding { get; set; }
    public int? Release { get; set; }
    public int Attack { get; set; } = 1;
    public int IntroRelease { get; set; } = 1;
}
