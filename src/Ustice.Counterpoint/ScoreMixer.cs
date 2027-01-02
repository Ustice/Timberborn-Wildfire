namespace Ustice.Counterpoint;

/// <summary>
/// Mixes interleaved stereo PCM. A single producer publishes complete requests.
/// One audio callback owns Render and all playback positions.
/// </summary>
#if !COUNTERPOINT_EMBEDDED
public
#endif
sealed class ScoreMixer
{
    private const int Silent = -2, Ending = -1;
    private readonly int _bar, _transition, _attack, _introFade, _endingTransition, _release;
    private readonly float[][] _sections;
    private readonly float[] _ending, _intro;
    private readonly Voice[] _voices;
    private volatile Request _requested = Request.Stop;
    private volatile bool _finished;
    private Request _active = Request.Stop;
    private int _previous = Silent;
    private long _frame, _tail, _tailLength;
    private int _introRemaining;

    public bool Finished => _finished;

    public ScoreMixer(int framesPerBar, float[][] sections, float[] ending, Layer[]? layers = null,
        float[]? intro = null, Fades? fades = null)
    {
        if (framesPerBar <= 0) throw new ArgumentOutOfRangeException(nameof(framesPerBar));
        _bar = framesPerBar;
        fades ??= new Fades();
        _transition = fades.Transition ?? Math.Max(1, _bar / 2);
        _endingTransition = fades.IntoEnding ?? _transition;
        _attack = fades.Attack;
        _introFade = fades.IntroRelease;
        _release = fades.Release ?? _bar;
        if (_transition < 1 || _transition > _bar || _endingTransition < 1 || _endingTransition > _bar)
            throw new ArgumentException("Transitions must fit within a bar.");
        if (_attack <= 0 || _introFade <= 0 || _release <= 0)
            throw new ArgumentException("Fade times must be positive.");
        if (sections == null || sections.Length == 0) throw new ArgumentException("Supply at least one section.");
        _sections = (float[][])sections.Clone();
        foreach (var loop in _sections) Validate(loop, true);
        Validate(ending, false);
        _ending = ending;
        if (intro != null) Validate(intro, false);
        _intro = intro ?? Array.Empty<float>();
        layers ??= Array.Empty<Layer>();
        _voices = new Voice[layers.Length];
        for (int i = 0; i < _voices.Length; ++i)
        {
            var layer = layers[i] ?? throw new ArgumentException("Missing layer.");
            Validate(layer.Samples, true);
            if (layer.EndingAccent != null) Validate(layer.EndingAccent, false);
            _voices[i] = new Voice(layer);
        }
    }

    private void Validate(float[] samples, bool loop)
    {
        if (samples == null || samples.Length == 0 || samples.Length % 2 != 0)
            throw new ArgumentException("Expected nonempty stereo audio.");
        if (loop && samples.Length / 2 % _bar != 0)
            throw new ArgumentException("Loops must contain whole bars.");
    }

    /// <summary>Start or change section at the next bar. The intro plays only from silence.</summary>
    public void Play(int section, ReadOnlySpan<float> gains = default, int introFrames = 0)
    {
        if ((uint)section >= (uint)_sections.Length) throw new ArgumentOutOfRangeException(nameof(section));
        if (introFrames < 0 || introFrames > _intro.Length / 2) throw new ArgumentOutOfRangeException(nameof(introFrames));
        Publish(section, gains, introFrames);
    }

    /// <summary>Play the ending once. Layers can sustain beyond the ending recording.</summary>
    public void Resolve(ReadOnlySpan<float> gains = default, int extraFrames = 0)
    {
        if (extraFrames < 0) throw new ArgumentOutOfRangeException(nameof(extraFrames));
        Publish(Ending, gains, extraFrames);
    }

    /// <summary>Request silence on the next bar without playing the ending.</summary>
    public void Stop() => _requested = Request.Stop;

    private void Publish(int section, ReadOnlySpan<float> gains, int frames)
    {
        if (gains.Length != _voices.Length) throw new ArgumentException("Supply one gain per layer.");
        var last = _requested;
        if (last.Section == section && last.Frames == frames && gains.SequenceEqual(last.Gains)) return;
        foreach (float gain in gains)
            if (!(gain >= 0 && gain <= 1)) throw new ArgumentOutOfRangeException(nameof(gains));
        _requested = new Request(section, gains.ToArray(), frames);
    }

    private sealed class Request
    {
        internal static readonly Request Stop = new(Silent, Array.Empty<float>(), 0);
        internal readonly int Section, Frames;
        internal readonly float[] Gains;

        internal Request(int section, float[] gains, int frames)
        {
            Section = section;
            Gains = gains;
            Frames = frames;
        }
    }

    // Read once per bar. A producer may change its mind during the intro or
    // a fade without tearing a section away from the gains published with it.
    private bool Boundary()
    {
        var next = _requested;
        if (next.Section == Silent || (_active.Section == Silent && next.Section == Ending))
        {
            _active = Request.Stop;
            if (next.Section == Ending) _finished = true;
            return false;
        }

        if (_active.Section == Silent)
        {
            _finished = false;
            _frame = 0;
            _introRemaining = next.Frames;
            foreach (var voice in _voices) voice.Reset();
            _active = next;
            if (_introRemaining > 0) return true;
        }

        _previous = _active.Section;
        _active = next;
        if (next.Section == Ending && _previous != Ending)
        {
            _tail = 0;
            _tailLength = _ending.Length / 2L + next.Frames;
        }
        for (int i = 0; i < _voices.Length; i++)
            _voices[i].Target(next.Gains[i], next.Section == Ending);
        return true;
    }

    /// <summary>Fill a complete block of interleaved stereo frames, including silence.</summary>
    public void Render(Span<float> output)
    {
        if (output.Length % 2 != 0) throw new ArgumentException("Expected complete stereo frames.");
        for (int p = 0; p < output.Length; p += 2)
        {
            int phase = (int)(_frame % _bar);
            if (_introRemaining == 0 && phase == 0 && !Boundary())
            {
                output.Slice(p).Clear();
                return;
            }
            if (_introRemaining > 0)
            {
                RenderIntro(output.Slice(p, 2));
                continue;
            }
            bool ending = _active.Section == Ending;
            float fade = Math.Min(1, (float)phase / (ending ? _endingTransition : _transition));
            float end = ending ? Math.Min(1, (float)(_tailLength - _tail) / _release) : 1;
            float attack = Math.Min(1, (float)_frame / _attack);
            foreach (var voice in _voices) voice.Advance(_frame);
            for (int channel = 0; channel < 2; channel++)
            {
                float main = Part(_active.Section, channel);
                if (_previous != _active.Section && fade < 1)
                    main = (1 - fade) * Part(_previous, channel) + fade * main;
                float value = attack * main;
                foreach (var voice in _voices) value += voice.Sample(channel);
                output[p + channel] = Math.Clamp(value * end, -1f, 1f);
            }
            ++_frame;
            if (ending || _previous == Ending) ++_tail;
            if (ending && _tail >= _tailLength)
            {
                _active = Request.Stop;
                _frame = 0;
                _finished = true;
            }
        }
    }

    private void RenderIntro(Span<float> output)
    {
        float gain = Math.Min(1, (float)_introRemaining / _introFade);
        for (int c = 0; c < 2; ++c)
        {
            float value = Once(_intro, _frame, c);
            for (int i = 0; i < _voices.Length; ++i)
                if (_active.Gains[i] > 0 && _voices[i].Layer.PlayDuringIntro)
                    value += Once(_voices[i].Layer.Samples, _frame, c);
            output[c] = Math.Clamp(value * gain, -1f, 1f);
        }
        ++_frame;
        if (--_introRemaining == 0) _frame = 0;
    }

    private float Part(int section, int channel)
    {
        if (section != Ending)
        {
            var loop = _sections[section];
            return loop[(int)(_frame % (loop.Length / 2)) * 2 + channel];
        }
        float value = Once(_ending, _tail, channel);
        foreach (var voice in _voices)
            if (voice.Heard && voice.Layer.EndingAccent is { } accent)
                value += Once(accent, _tail, channel);
        return value;
    }

    private static float Once(float[] samples, long frame, int channel) =>
        frame < samples.Length / 2 ? samples[(int)frame * 2 + channel] : 0;

    private sealed class Voice
    {
        internal readonly Layer Layer;
        internal bool Heard { get; private set; }
        private float _gain, _target, _step;
        private int _position, _offset;

        internal Voice(Layer layer) => Layer = layer;

        internal void Reset()
        {
            Heard = false;
            _gain = 0;
            _position = 0;
        }

        internal void Target(float gain, bool ending)
        {
            _target = gain;
            _step = ending ? Layer.EndingStep : Layer.Step;
            if (!ending && gain > 0) Heard = true;
        }

        internal void Advance(long frame)
        {
            _gain += Math.Clamp(_target - _gain, -_step, _step);
            if (_gain == 0)
            {
                _position = 0;
                return;
            }
            int frames = Layer.Samples.Length / 2;
            _offset = (Layer.RestartOnEntry ? _position : (int)(frame % frames)) * 2;
            if (Layer.RestartOnEntry) _position = (_position + 1) % frames;
        }

        internal float Sample(int channel) => _gain == 0 ? 0 : _gain * Layer.Samples[_offset + channel];
    }
}
