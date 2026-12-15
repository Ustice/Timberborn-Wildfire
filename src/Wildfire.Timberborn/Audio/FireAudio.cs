using Timberborn.SingletonSystem;
using Timberborn.SoundSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.Audio;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Audio;

// One shared set of ambient loops and two event voices for the settlement.
// Only frame updates touch Unity audio. No additional simulation readback.
public sealed class FireAudio : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ISoundSystem _sound;
    private readonly SpeedManager _speed;

    private readonly ITimberbornWindProvider _wind;
    private readonly FireAmbience _fires = new();
    private readonly List<Vector3> _coughs = new();
    private readonly List<AudioSource> _voices = new(5);
    private Task<Samples>? _generating;
    private AudioSource? _crackle, _roar, _gust, _spray, _cough;
    private Vector3? _burst;
    private float _cooldown, _untilListen;
    private FireMix _mix, _target;
    private bool _started, _failed, _paused;
    private TimberbornComputeFireSimulator? _source;

    public FireAudio(TimberbornFireRuntime runtime, ISoundSystem sound, SpeedManager speed, ITimberbornWindProvider wind)
    {
        _runtime = runtime;
        _sound = sound;
        _speed = speed;
        _wind = wind;
    }

    public void UpdateSingleton()
    {
        if (_failed) return;
        try
        {
            var simulator = _runtime.AudioField;
            if (!ReferenceEquals(_source, simulator))
            {
                if (_source != null) Reset();
                if (simulator == null) return;
                if (!_started)
                {
                    _generating ??= Task.Run(Samples.Generate);
                    if (!_generating.IsCompleted) return;
                    Start(_generating.GetAwaiter().GetResult());
                    _generating = null;
                }
                var cells = simulator.SettledFireCells();
                if (cells.IsEmpty) return;
                _fires.Reset(cells);
                _source = simulator;
            }
            if (simulator == null) return;
            bool paused = _speed.CurrentSpeed == 0;
            if (_paused != paused)
            {
                _paused = paused;
                foreach (var voice in _voices) SetPaused(voice, paused);
            }
            if (!paused) Play(simulator.Grid, _sound.ListenerPosition);
        }
        catch (Exception error)
        {
            _failed = true;
            Debug.LogWarning("Wildfire sound disabled: " + error.Message);
            Unload();
        }
        finally { _burst = null; _coughs.Clear(); }
    }

    private sealed record Samples(float[] Crackle, float[] Roar, float[] Gust, float[] Spray, float[] Cough)
    {
        internal static Samples Generate() => new(FireSounds.Crackle(), FireSounds.Roar(),
            FireSounds.Gust(), FireSounds.Spray(), FireSounds.Cough());
    }

    private void Start(Samples samples)
    {
        var group = UnityEngine.Resources.FindObjectsOfTypeAll<AudioMixer>()
            .SelectMany(m => m.FindMatchingGroups("Environment")).FirstOrDefault(g => g.name == "Environment")
            ?? throw new InvalidOperationException("Environment mixer unavailable.");
        _crackle = Add(group, "Crackle", samples.Crackle, FireAmbience.Range, true);
        _roar = Add(group, "Roar", samples.Roar, FireAmbience.Range, true);
        _gust = Add(group, "Gust", samples.Gust, FireAmbience.Range, true);
        _spray = Add(group, "Spray", samples.Spray, 18);
        _cough = Add(group, "Cough", samples.Cough, 12);
        _runtime.CompletedFireTick += Observe;
        _runtime.Cough += Hear;
        _started = true;
        Trace("ready mixer=" + group.name);
    }

    private AudioSource Add(AudioMixerGroup group, string name, float[] samples, float range, bool loop = false)
    {
        var source = Create(group, name, samples, range, loop);
        _voices.Add(source);
        return source;
    }

    internal static AudioSource Create(AudioMixerGroup group, string name, float[] samples, float range, bool loop)
    {
        var clip = AudioClip.Create("Wildfire " + name, samples.Length, 1, FireSounds.Rate, false);
        GameObject? emitter = null;
        try
        {
            if (!clip.SetData(samples, 0)) throw new InvalidOperationException("Cannot load " + clip.name);
            emitter = new GameObject(clip.name);
            var source = emitter.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = group;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2;
            source.maxDistance = range;
            source.dopplerLevel = 0;
            source.loop = loop;
            source.volume = loop ? 0 : 1;
            source.clip = clip;
            return source;
        }
        catch
        {
            if (emitter != null) UnityEngine.Object.Destroy(emitter);
            UnityEngine.Object.Destroy(clip);
            throw;
        }
    }

    private void Observe(GpuFireStepResult step) => _fires.Observe(step.Deltas);

    internal void Spray(Vector3 origin) => _burst = origin;
    private void Hear(Vector3 position) => _coughs.Add(position);

    private void Play(FireGrid grid, Vector3 listener)
    {
        float elapsed = Math.Min(Time.unscaledDeltaTime, .1f);
        _cooldown -= elapsed;
        if (_burst is { } origin) Trigger(_spray!, origin, listener);
        if (_cooldown <= 0 && _coughs.Count != 0)
        {
            var nearest = _coughs[0];
            foreach (var p in _coughs)
                if ((listener - p).sqrMagnitude < (listener - nearest).sqrMagnitude) nearest = p;
            if (Trigger(_cough!, nearest, listener)) _cooldown = 2.4f;
        }

        _untilListen -= elapsed;
        if (_untilListen <= 0)
        {
            _untilListen = .1f;
            var scene = _fires.Listen(grid, listener.x, listener.z, listener.y);
            _target = default;
            if (scene.Nearest >= 0)
            {
                var (x, y, z) = grid.FromIndex(scene.Nearest);
                var position = new Vector3(x + .5f, z + .5f, y + .5f);
                _crackle!.transform.position = _roar!.transform.position = _gust!.transform.position = position;
                _target = scene.Mix(_wind.CurrentWind.Strength);
            }
        }

        var next = _mix.Toward(_target, elapsed);
        if (next == _mix) return;
        _crackle!.volume = next.Crackle;
        _roar!.volume = next.Roar;
        _gust!.volume = next.Gust;
        // Keep even muted layers advancing until the whole fire goes quiet.
        if (_mix == default)
        {
            _crackle.Play();
            _roar.Play();
            _gust.Play();
            Trace("fire");
        }
        else if (next == default)
        {
            _crackle.Stop();
            _roar.Stop();
            _gust.Stop();
            Trace("quiet");
        }
        _mix = next;
    }

    private static bool Trigger(AudioSource source, Vector3 point, Vector3 listener)
    {
        float distance = Vector3.Distance(point, listener);
        if (source.isPlaying || distance >= source.maxDistance) return false;
        source.transform.position = point;
        source.Play();
        Trace(source.clip.name + " distance=" + distance.ToString("F1"));
        return true;
    }

    private static void SetPaused(AudioSource source, bool paused)
    {
        if (paused) source.Pause(); else source.UnPause();
    }

    [System.Diagnostics.Conditional("WILDFIRE_STAGE_TRACE")]
    [System.Diagnostics.Conditional("WILDFIRE_VERIFY_PROJECTION")]
    private static void Trace(string text) => Debug.Log("wildfire_audio " + text);

    private void Reset()
    {
        foreach (var voice in _voices) voice.Stop();
        _source = null;
        _fires.Reset(default);
        _coughs.Clear();
        _burst = null;
        _target = _mix = default;
        _cooldown = _untilListen = 0;
        _paused = false;
    }

    public void Unload()
    {
        _runtime.CompletedFireTick -= Observe;
        _runtime.Cough -= Hear;
        Reset();
        foreach (var source in _voices)
        {
            UnityEngine.Object.Destroy(source.clip);
            UnityEngine.Object.Destroy(source.gameObject);
        }
        _voices.Clear();
        _crackle = _roar = _gust = _spray = _cough = null;
        _started = false;
        _generating = null;
    }
}
