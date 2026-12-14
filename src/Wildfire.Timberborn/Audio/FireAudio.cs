using Timberborn.SingletonSystem;
using Timberborn.SoundSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.Audio;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Audio;

// Three sources for the entire settlement. Only frame updates touch audio.
// Callbacks record positions, never consume random numbers or start a readback.
public sealed class FireAudio : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ISoundSystem _sound;
    private readonly SpeedManager _speed;

    public FireAudio(TimberbornFireRuntime runtime, ISoundSystem sound, SpeedManager speed)
    {
        _runtime = runtime;
        _sound = sound;
        _speed = speed;
    }
    private readonly HashSet<int> _burning = new();
    private readonly List<Vector3> _coughs = new();
    private AudioSource? _grove, _spray, _cough;
    private Vector3? _burst;
    private float _cooldown;
    private bool _started, _failed, _paused;
    private TimberbornComputeFireSimulator? _source;

    public void UpdateSingleton()
    {
        if (_failed) return;
        try
        {
            if (_runtime.AudioField is not { } simulator) return;
            if (!_started) Start();
            if (!ReferenceEquals(simulator, _source))
            {
                var cells = simulator.SettledFireCells();
                if (cells.IsEmpty) return;
                _burning.Clear();
                for (int i = 0; i < cells.Length; i++)
                    if (PackedCell.BurningLevel(cells[i]) != 0) _burning.Add(i);
                _source = simulator;
            }
            bool paused = _speed.CurrentSpeed == 0;
            if (_paused != paused)
            {
                _paused = paused;
                SetPaused(_grove!, paused);
                SetPaused(_cough!, paused);
                SetPaused(_spray!, paused);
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

    private void Start()
    {
        var group = UnityEngine.Resources.FindObjectsOfTypeAll<AudioMixer>()
            .SelectMany(m => m.FindMatchingGroups("Environment")).FirstOrDefault(g => g.name == "Environment")
            ?? throw new InvalidOperationException("Environment mixer unavailable.");
        _grove = Create(group, "Fire", FireSounds.Grove(), 32);
        _grove.loop = true;
        _grove.volume = 0;
        _spray = Create(group, "Spray", FireSounds.Spray(), 18);
        _cough = Create(group, "Cough", FireSounds.Cough(), 12);
        _runtime.CompletedFireTick += Observe;
        _runtime.Cough += Hear;
        _started = true;
        Trace("ready mixer=" + group.name);
    }

    private static AudioSource Create(AudioMixerGroup group, string name, float[] samples, float range)
    {
        var clip = AudioClip.Create("Wildfire " + name, samples.Length, 1, FireSounds.Rate, false);
        clip.SetData(samples, 0);
        var emitter = new GameObject(clip.name);
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.outputAudioMixerGroup = group;
        source.spatialBlend = 1;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2;
        source.maxDistance = range;
        source.dopplerLevel = 0;
        source.clip = clip;
        return source;
    }

    private void Observe(GpuFireStepResult step)
    {
        foreach (var delta in step.Deltas)
            if (PackedCell.BurningLevel(delta.NewCell) != 0) _burning.Add(delta.CellIndex);
            else _burning.Remove(delta.CellIndex);
    }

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
        var fire = _grove!;
        int nearby = 0;
        float closest = fire.maxDistance * fire.maxDistance;
        Vector3 at = default;
        foreach (int cell in _burning)
        {
            var (x, y, z) = grid.FromIndex(cell);
            var p = new Vector3(x + .5f, z + .5f, y + .5f);
            float distance = (p - listener).sqrMagnitude;
            if (distance >= fire.maxDistance * fire.maxDistance) continue;
            nearby++;
            if (distance < closest) { at = p; closest = distance; }
        }
        float gain = nearby < 4 ? 0 : Math.Min(.75f, .18f + .025f * nearby);
        if (gain > 0)
        {
            fire.transform.position = at;
            if (!fire.isPlaying) { fire.Play(); Trace("fire cells=" + nearby); }
        }
        fire.volume = Mathf.MoveTowards(fire.volume, gain, elapsed * .85f);
        if (fire.volume == 0 && fire.isPlaying) { fire.Stop(); Trace("quiet"); }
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

    public void Unload()
    {
        _runtime.CompletedFireTick -= Observe;
        _runtime.Cough -= Hear;
        foreach (var source in new[] { _grove, _spray, _cough })
        {
            if (source == null) continue;
            source.Stop();
            UnityEngine.Object.Destroy(source.clip);
            UnityEngine.Object.Destroy(source.gameObject);
        }
        _started = false;
        _source = null;
        _burning.Clear();
    }
}
