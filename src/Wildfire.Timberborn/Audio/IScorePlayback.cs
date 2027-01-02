namespace Wildfire.Timberborn.Audio;

internal interface IScorePlayback
{
    bool Finished { get; }
    int RenderedBlocks { get; }
    void Request(Passage passage, ScoreColor colors, float lead);
    void Render(float[] output);
}
