namespace Wildfire.Timberborn.Audio;

// Only the audio callback advances this clock. The game publishes the requested
// passage and colors atomically. All loops share the same bar boundaries.
internal sealed class IncidentMixer
{
    private const int Bar = ScoreTransport.Bar;
    private const int Rate = ScoreFiles.Rate;
    private readonly float[][] _sections;
    private readonly ScoreLayers _layers;
    private volatile int _command = (int)Passage.Silent;
    private volatile bool _finished;
    private volatile int _blocks;
    internal int RenderedBlocks => _blocks;
    private long _tick;
    private int _intro, _crewTick, _tail, _tailLength;
    private Passage _current = Passage.Silent, _previous = Passage.Silent;
    private ScoreColor _colors;
    private bool _responded;
    private float _crew, _dry, _water, _bank;
    internal bool Finished => _finished;

    internal IncidentMixer(ScoreFiles files)
    {
        _layers = files.Layers ?? throw new ArgumentException("Missing score layers.");
        _sections = files.Sections;
        for (int i = 0; i < (int)Passage.Relief; i++)
            if (_sections[i].Length == 0 || _sections[i].Length % (2 * Bar) != 0)
                throw new ArgumentException("Invalid fire loop length.");
    }

    internal void Request(Passage passage, ScoreColor colors, float lead)
    {
        int frames = (int)(Math.Clamp(lead, 0, 3.75f) * Rate);
        _command = (int)passage | ((int)colors << 4) | (frames << 8);
    }

    private void Begin(Passage target, int command)
    {
        _current = _previous = target;
        _intro = command >> 8;
        _tick = _crewTick = 0;
        _responded = _finished = false;
        _bank = _dry = _water = _crew = 0;
        _colors = (ScoreColor)((command >> 4) & 15);
    }

    private void Boundary(Passage target, ScoreColor colors)
    {
        _colors = colors;
        _previous = _current;
        _current = target;
        if (target == Passage.Relief && _previous != Passage.Relief)
        {
            _tail = 0;
            _tailLength = _sections[(int)Passage.Relief].Length / 2;
            if ((colors & ScoreColor.Tainted) != 0) _tailLength += 6 * Bar;
        }
        if (target < Passage.Relief && (colors & ScoreColor.Crew) != 0) _responded = true;
    }

    public void Render(float[] output)
    {
        for (int p = 0; p < output.Length; p += 2)
        {
            if (_current == Passage.Silent || (_tick % Bar == 0 && _intro == 0))
            {
                int command = _command;
                var request = (Passage)(command & 15);
                if (request == Passage.Silent || (_current == Passage.Silent && request == Passage.Relief))
                {
                    if (request == Passage.Relief) _finished = true;
                    _current = Passage.Silent;
                    Array.Clear(output, p, output.Length - p);
                    return;
                }
                if (_current == Passage.Silent) Begin(request, command);
                if (_intro == 0) Boundary(request, (ScoreColor)((command >> 4) & 15));
            }
            if (p == 0) _blocks++;
            if (_intro > 0)
            {
                float gain = Math.Min(1, _intro / 1500f);
                for (int c = 0; c < 2; ++c)
                    output[p+c] = gain * (Once(_layers.Entry, _tick, c) +
                        ((_colors & ~ScoreColor.Crew) == 0 ? Once(_layers.Bank, _tick, c) : 0));
                _tick++;
                if (--_intro == 0) _tick = 0;
                continue;
            }
            bool relief = _current == Passage.Relief;
            bool crew = !relief && (_colors & ScoreColor.Crew) != 0;
            _crew = Approach(_crew, crew ? 1 : 0, relief ? 1f / 5500 : 1f / Bar);
            _dry = Approach(_dry, !relief && (_colors & ScoreColor.Drought) != 0 ? 1 : 0, 1f / (4 * Bar));
            float risk = (_colors & ScoreColor.Tainted) != 0 ? 1 : (_colors & ScoreColor.Badtide) != 0 ? .32f : 0;
            _water = Approach(_water, risk, 1f / (4 * Bar));
            _bank = Approach(_bank, risk == 0 && (_colors & ScoreColor.Drought) == 0 ? (relief ? 1 : .3f) : 0, 1f / (3 * Bar));
            float end = relief ? Math.Min(1, (_tailLength - _tail) / (float)(Bar * 2)) : 1;
            float fade = Math.Min(1, (_tick % Bar) / (relief ? 6000f : Bar * .5f));
            for (int c = 0; c < 2; ++c)
            {
                float main = Part(_current, c);
                if (_previous != _current && fade < 1)
                    main = (1 - fade) * Part(_previous, c) + fade * main;
                float value = Math.Min(1, _tick / 960f) * main + _bank * Loop(_layers.Bank, _tick, c);
                if (_crew > 0) value += _crew * Loop(_layers.Crew, _crewTick, c);
                if (_water > 0) value += _water * Loop(_layers.Water, _tick, c);
                if (_dry > 0) value += _dry * Loop(_layers.Dry, _tick, c);
                output[p+c] = Math.Clamp(value * end, -1f, 1f);
            }
            _crewTick = _crew > 0 ? (_crewTick + 1) % (_layers.Crew.Length / 2) : 0;
            // Each layer loops independently. Resetting the clock would restart the fade-in.
            _tick++;
            if (relief || _previous == Passage.Relief) _tail++;
            if (relief && _tail >= _tailLength)
            {
                _current = Passage.Silent;
                _finished = true;
            }
        }
    }

    private float Part(Passage section, int channel)
    {
        var data = _sections[(int)section];
        if (section != Passage.Relief) return Loop(data, _tick, channel);
        return Once(data, _tail, channel) + (_responded ? Once(_layers.Exhale, _tail, channel) : 0);
    }

    private static float Approach(float x, float y, float step) => Math.Clamp(y, x - step, x + step);
    private static float Loop(float[] data, long tick, int c) => data[(tick % (data.Length / 2)) * 2 + c];
    private static float Once(float[] data, long tick, int c) => tick < data.Length / 2 ? data[tick * 2 + c] : 0;
}
