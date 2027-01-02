using UnityEngine;
using UnityEngine.Audio;

namespace Wildfire.Timberborn.Audio;

// Only the game's music emitter is attenuated. Leave its playlist, weather
// events, mixer settings and the player's volume preferences running normally.
internal sealed class ScorePlayer : IDisposable
{
    private readonly GameObject _emitter = new("Wildfire music");
    private readonly GameObject _native;
    private readonly List<AudioSource> _sources = new();
    private readonly Dictionary<AudioSource, MusicLevel> _levels = new();
    private readonly List<AudioSource> _voices = new();
    private readonly AudioSource? _accident;
    private readonly AudioSource _music;
    private readonly ScoreTransport _transport;
    private readonly IncidentMixer? _mixer;
    private readonly NativeCues? _cues;
    private ScoreColor _colors;
    private float _blend, _fadeRate, _announcement, _lead;
    private AudioClip? _plannedClip;
    private bool _paused;
    private Passage _current = Passage.Silent;

    internal ScorePlayer(GameObject native, AudioMixerGroup group, ScoreFiles files)
    {
        _native = native;
        try
        {
            _transport = new ScoreTransport(files.Sections);
            _cues = files.Layers?.Cues;
            _mixer = files.Layers == null ? null : new IncidentMixer(files);
            _music = Add(group, true);
            _music.clip = AudioClip.Create("Wildfire score", ScoreTransport.Bar * 2, ScoreFiles.Channels,
                ScoreFiles.Rate, true, Render);
            if (files.Accident != null)
            {
                _accident = Add(group, false);
                _accident.clip = AudioClip.Create("Wildfire workshop", files.Accident.Length / ScoreFiles.Channels,
                    ScoreFiles.Channels, ScoreFiles.Rate, false);
                if (!_accident.clip.SetData(files.Accident, 0)) throw new InvalidOperationException("Could not load cue.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private AudioSource Add(AudioMixerGroup group, bool loop)
    {
        var voice = _emitter.AddComponent<AudioSource>();
        _voices.Add(voice);
        voice.playOnAwake = false;
        voice.priority = 0; // Match GameMusicPlayer when a busy settlement exhausts real voices.
        voice.spatialBlend = 0;
        voice.outputAudioMixerGroup = group;
        voice.loop = loop;
        voice.volume = 0;
        return voice;
    }

    private void Render(float[] output)
    {
        if (_mixer == null) _transport.Render(output);
        else _mixer.Render(output);
    }

    internal bool FinishedRelief => _current == Passage.Relief && (_mixer?.Finished ?? _transport.Finished);

    internal void Update(Passage target, ScoreColor colors, bool sting, float elapsed)
    {
        if (sting && _accident != null)
        {
            _accident.volume = .75f;
            _accident.Play();
        }
        bool warning = _accident != null && _accident.isPlaying;
        if (_current == Passage.Silent && target == Passage.Silent && !warning && _blend == 0) return;
        if (!_native) throw new InvalidOperationException("Game music emitter was removed.");
        // Sounds.CreateAudioSourceRoot parents clip-specific emitters under GameMusicPlayer.
        _native.GetComponentsInChildren(false, _sources);
        bool starting = _current == Passage.Silent && target != Passage.Silent;
        bool stopping = _current != Passage.Silent && target == Passage.Silent;
        bool covering = target != Passage.Silent || warning;
        bool urgent = target is Passage.Building or Passage.Crisis || warning;
        var source = PlayingSource();
        var clip = source ? source!.clip : null;
        bool replaced = clip != _plannedClip;
        if (source && source!.outputAudioMixerGroup && (starting || replaced))
            _music.outputAudioMixerGroup = source.outputAudioMixerGroup;
        if (starting || stopping || replaced || _fadeRate == 0 || (urgent && _blend < 1))
        {
            float fade = urgent ? .65f : Duration(source, covering);
            _fadeRate = 1 / fade;
            _plannedClip = clip;
        }
        bool changed = colors != _colors;
        if (!starting && covering && ((_colors ^ colors) & (ScoreColor.Badtide | ScoreColor.Drought)) != 0)
            _announcement = 3.5f;
        _colors = colors;
        _announcement = Math.Max(0, _announcement - elapsed);
        _transport.Requested = target;
        if (starting) _lead = (1 - _blend) / _fadeRate;
        _mixer?.Request(target, colors, _lead);
        if (starting) _music.Play();
        if (stopping) _music.Stop();
        if (target != _current || changed || replaced)
            Debug.Log($"wildfire_music passage={target} color={colors} native={clip?.name} playing={_music.isPlaying} blocks={_mixer?.RenderedBlocks}");
        _current = target;
        float gain = warning ? .16f : _announcement > 0 ? .55f : .92f;
        _music.volume = Mathf.MoveTowards(_music.volume, gain, elapsed * (warning ? 4f : 1.4f));
        _blend = Mathf.MoveTowards(_blend, covering ? 1 : 0, elapsed * _fadeRate);
        if (_blend > 0) DuckNative();
        else RestoreNative();
    }

    private AudioSource? PlayingSource()
    {
        foreach (var source in _sources)
            if (source && source.isPlaying && source.clip) return source;
        return null;
    }

    private float Duration(AudioSource? source, bool entering)
    {
        if (!source || !source!.clip) return entering ? .8f : 2;
        var clip = source.clip;
        if (_cues == null || clip.frequency != ScoreFiles.Rate || Math.Abs(source.pitch - 1) > .001f)
            return entering ? 2.25f : 3;
        return _cues.Fade(clip.name, clip.samples, source.timeSamples, entering);
    }

    private void DuckNative()
    {
        // Weather transitions can replace the source while the incident is in progress.
        foreach (var source in _sources)
        {
            _levels.TryGetValue(source, out var level);
            level = level.Duck(source.volume, _blend * _blend * (3 - 2 * _blend));
            _levels[source] = level;
            source.volume = level.Applied;
        }
    }

    private void RestoreNative()
    {
        foreach (var pair in _levels)
            if (pair.Key) pair.Key.volume = pair.Value.Restore(pair.Key.volume);
        if (_levels.Count > 0) Debug.Log("wildfire_music restored native");
        _levels.Clear();
    }

    internal void Pause(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        foreach (var voice in _voices)
            if (paused) voice.Pause(); else voice.UnPause();
        if (!paused) return;
        RestoreNative();
        _blend = 0;
    }

    public void Dispose()
    {
        RestoreNative();
        foreach (var voice in _voices)
            if (voice && voice.clip) UnityEngine.Object.Destroy(voice.clip);
        UnityEngine.Object.Destroy(_emitter);
    }
}
