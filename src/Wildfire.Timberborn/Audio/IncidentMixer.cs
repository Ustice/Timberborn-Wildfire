using Ustice.Counterpoint;

namespace Wildfire.Timberborn.Audio;

// Map Wildfire's incidents to the arrangement of Embers on the Wind.
// Only the audio callback advances the shared clock.
internal sealed class IncidentMixer
{
    private const int Bar = ScoreTransport.Bar;
    private readonly ScoreMixer _mixer;
    private readonly int _introFrames;
    private volatile int _blocks;
    internal int RenderedBlocks => _blocks;
    internal bool Finished => _mixer.Finished;

    internal IncidentMixer(ScoreFiles files)
    {
        var layers = files.Layers ?? throw new ArgumentException("Missing score layers.");
        _introFrames = layers.Entry.Length / ScoreFiles.Channels;
        _mixer = new ScoreMixer(Bar, files.Sections[..(int)Passage.Relief], files.Sections[(int)Passage.Relief],
            new[]
            {
                new Layer(layers.Bank, 3 * Bar, playDuringIntro: true),
                new Layer(layers.Crew, Bar, restartOnEntry: true, endingAccent: layers.Exhale, endingFadeFrames: 5500),
                new Layer(layers.Water, 4 * Bar),
                new Layer(layers.Dry, 4 * Bar)
            },
            intro: layers.Entry, endingTransitionFrames: 6000, releaseFrames: 2 * Bar,
            attackFrames: 960, introFadeFrames: 1500);
    }

    internal void Request(Passage passage, ScoreColor colors, float lead)
    {
        if (passage == Passage.Silent)
        {
            _mixer.Stop();
            return;
        }
        bool ending = passage == Passage.Relief;
        bool tainted = (colors & ScoreColor.Tainted) != 0;
        bool drought = (colors & ScoreColor.Drought) != 0;
        float water = tainted ? 1 : (colors & ScoreColor.Badtide) != 0 ? .32f : 0;
        ReadOnlySpan<float> gains = stackalloc float[]
        {
            water == 0 && !drought ? (ending ? 1 : .3f) : 0,
            !ending && (colors & ScoreColor.Crew) != 0 ? 1 : 0,
            water,
            !ending && drought ? 1 : 0
        };
        if (ending)
            _mixer.Resolve(gains, extraFrames: tainted ? 6 * Bar : 0);
        else
            _mixer.Play((int)passage, gains, Math.Min(_introFrames, (int)(Math.Clamp(lead, 0, 3.75f) * ScoreFiles.Rate)));
    }

    public void Render(float[] output)
    {
        _mixer.Render(output);
        _blocks++;
    }
}
