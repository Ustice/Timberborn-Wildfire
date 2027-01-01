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
    private float _blend;
    private bool _paused;
    private Passage _current = Passage.Silent;

    internal ScorePlayer(GameObject native, AudioMixerGroup group, ScoreFiles files)
    {
        _native = native;
        try
        {
            _transport = new ScoreTransport(files.Sections);
            _music = Add(group, true);
            _music.clip = AudioClip.Create("Wildfire score", ScoreTransport.Bar * 2, ScoreFiles.Channels,
                ScoreFiles.Rate, true, _transport.Render);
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
        voice.spatialBlend = 0;
        voice.outputAudioMixerGroup = group;
        voice.loop = loop;
        voice.volume = 0;
        return voice;
    }

    internal bool FinishedRelief => _current == Passage.Relief && _transport.Finished;

    internal void Update(Passage target, bool sting, float elapsed)
    {
        if (sting && _accident != null)
        {
            _accident.volume = .75f;
            _accident.Play();
        }
        bool warning = _accident != null && _accident.isPlaying;
        if (_current == Passage.Silent && target == Passage.Silent && !warning && _blend == 0) return;
        _transport.Requested = target;
        if (_current == Passage.Silent && target != Passage.Silent) _music.Play();
        if (_current != Passage.Silent && target == Passage.Silent) _music.Stop();
        _current = target;
        _music.volume = Mathf.MoveTowards(_music.volume, warning ? .16f : .72f, elapsed * (warning ? 4f : 1.2f));

        bool covering = target != Passage.Silent || warning;
        _blend = Mathf.MoveTowards(_blend, covering ? 1 : 0, elapsed * (covering ? 1.8f : .65f));
        if (_blend > 0) DuckNative();
        else RestoreNative();
    }

    private void DuckNative()
    {
        if (!_native) throw new InvalidOperationException("Game music emitter was removed.");
        _native.GetComponents(_sources);
        // Weather transitions can replace the source while the incident is in progress.
        foreach (var source in _sources)
        {
            _levels.TryGetValue(source, out var level);
            level = level.Duck(source.volume, _blend);
            _levels[source] = level;
            source.volume = level.Applied;
        }
    }

    private void RestoreNative()
    {
        foreach (var pair in _levels)
            if (pair.Key) pair.Key.volume = pair.Value.Restore(pair.Key.volume);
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
