namespace Wildfire.Timberborn.Audio;

// Only the audio thread owns the playheads. A game update can request another
// passage at any time without moving the beat or interrupting a crossfade.
internal sealed class ScoreTransport
{
    internal const int Bar = ScoreFiles.Rate * 5 / 4;
    private const int Pair = 2 * Bar;
    private const int Channels = ScoreFiles.Channels;
    private readonly float[][] _parts;
    private readonly int[] _resume = new int[(int)Passage.Relief];
    private Passage _current = Passage.Silent;
    private Passage _next = Passage.Silent;
    private int _frame;
    private int _incoming;
    private volatile bool _finished;
    internal volatile Passage Requested = Passage.Silent;

    internal bool Finished => _finished;

    internal ScoreTransport(float[][] parts)
    {
        if (parts.Length != (int)Passage.Silent) throw new ArgumentException("Expected four loops and an ending.");
        for (int i = 0; i < (int)Passage.Relief; i++)
            if (parts[i].Length == 0 || parts[i].Length % (Channels * Pair) != 0)
                throw new ArgumentException("Each loop must contain whole pairs of bars.");
        _parts = parts;
    }

    // Unity supplies interleaved stereo. No allocation, locking or engine
    // calls in this callback. A block may span any number of musical events.
    internal void Render(float[] data)
    {
        if (data.Length % Channels != 0) throw new ArgumentException("Expected complete stereo frames.");
        int offset = 0;
        while (offset < data.Length)
        {
            var request = Requested;
            if (_current == Passage.Silent)
            {
                if (request == Passage.Silent || (_finished && request == Passage.Relief))
                {
                    Array.Clear(data, offset, data.Length - offset);
                    return;
                }
                _current = _next = request;
                _finished = false;
                _frame = 0;
            }

            int phase = _frame % Pair;
            if (phase == Bar && request != Passage.Silent && request != _current)
                Prepare(request);

            var samples = _parts[(int)_current];
            int frames = Math.Min(Bar - phase % Bar, (data.Length - offset) / Channels);
            frames = Math.Min(frames, samples.Length / Channels - _frame);
            if (_next == _current)
                Array.Copy(samples, _frame * Channels, data, offset, frames * Channels);
            else
                Blend(samples, data, offset, frames, phase - Bar);
            offset += frames * Channels;
            _frame += frames;

            if (_next != _current && _frame % Pair == 0)
            {
                if (_current < Passage.Relief) _resume[(int)_current] = _frame % (samples.Length / Channels);
                _current = _next;
                _frame = _incoming;
            }
            else if (_frame == samples.Length / Channels)
            {
                _frame = 0;
                if (_current != Passage.Relief) continue;
                _current = _next = Passage.Silent;
                Array.Clear(_resume, 0, _resume.Length);
                _finished = true;
            }
        }
    }

    private void Prepare(Passage request)
    {
        _next = request;
        if (request == Passage.Relief)
        {
            _incoming = 0;
            return;
        }
        // Use the bar BEFORE the destination downbeat as the pickup. Returning
        // to a quieter passage continues the melody where it left off.
        int start = _resume[(int)request];
        _incoming = (start == 0 ? _parts[(int)request].Length / Channels : start) - Bar;
    }

    private void Blend(float[] samples, float[] data, int offset, int frames, int progress)
    {
        var incoming = _parts[(int)_next];
        for (int n = 0; n < frames; n++)
        {
            float t = (float)(progress + n) / Bar;
            // Keep the last beat before the coda. Its opening chord has its own attack.
            if (_next == Passage.Relief) t = Math.Max(0, 10 * t - 9);
            float angle = t * t * (3 - 2 * t) * (MathF.PI / 2);
            float from = MathF.Cos(angle), to = MathF.Sin(angle);
            for (int c = 0; c < Channels; c++)
            {
                float value = from * samples[(_frame + n) * Channels + c];
                if (_next != Passage.Relief) value += to * incoming[(_incoming + n) * Channels + c];
                data[offset++] = Math.Clamp(value, -1f, 1f);
            }
        }
        if (_next != Passage.Relief)
            _incoming = (_incoming + frames) % (incoming.Length / Channels);
    }
}
