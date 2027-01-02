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
    private Task<FireClips>? _generating;
    private FireVoices? _voices;
    private Vector3? _burst;
    private float _cooldown, _untilListen;
    private FireMix _target;
    private bool _failed, _paused;
    private TimberbornComputeFireSimulator? _source;

    public FireAudio(TimberbornFireRuntime runtime, ISoundSystem sound, SpeedManager speed, ITimberbornWindProvider wind)
    {
        _runtime = runtime;
        _sound = sound;
        _speed = speed;
        _wind = wind;
    }

    private bool _responding;
    internal void Responding() => _responding = true;

    internal bool TakeResponse()
    {
        bool value = _responding;
        _responding = false;
        return value;
    }

    internal int ActiveCells => _fires.ActiveCells;

    public void UpdateSingleton()
    {
        if (_failed) return;
        try
        {
            var simulator = _runtime.AudioField;
            if (_source != null && !ReferenceEquals(_source, simulator)) Reset();
            if (simulator == null) return;
            var voices = _voices ?? TryStart();
            if (voices == null) return;
            if (_source == null)
            {
                var cells = simulator.SettledFireCells();
                if (cells.IsEmpty) return;
                _fires.Reset(cells);
                _source = simulator;
            }
            bool paused = _speed.CurrentSpeed == 0;
            if (_paused != paused)
            {
                _paused = paused;
                voices.SetPaused(paused);
            }
            if (!paused) Play(voices, simulator.Grid, _sound.ListenerPosition);
        }
        catch (Exception error)
        {
            _failed = true;
            Debug.LogWarning("Wildfire sound disabled: " + error.Message);
            Unload();
        }
        finally { _burst = null; _coughs.Clear(); }
    }

    private FireVoices? TryStart()
    {
        _generating ??= Task.Run(FireClips.Generate);
        if (!_generating.IsCompleted) return null;
        var samples = _generating.GetAwaiter().GetResult();
        _generating = null;
        var group = UnityEngine.Resources.FindObjectsOfTypeAll<AudioMixer>()
            .SelectMany(m => m.FindMatchingGroups("Environment")).FirstOrDefault(g => g.name == "Environment")
            ?? throw new InvalidOperationException("Environment mixer unavailable.");
        // CameraHeightVolumeUpdater already fades Building with camera distance.
        // The world listener itself stays within three tiles of the ground.
        var spatial = group.audioMixer.FindMatchingGroups("Building").FirstOrDefault(g => g.name == "Building") ?? group;
        _voices = new FireVoices(spatial, samples);
        _runtime.CompletedFireTick += Observe;
        _runtime.Cough += Hear;
        FireVoices.Trace("ready mixer=" + spatial.name);
        return _voices;
    }

    private void Observe(GpuFireStepResult step) => _fires.Observe(step.Deltas);

    internal void Spray(Vector3 origin) => _burst = origin;
    private void Hear(Vector3 position) => _coughs.Add(position);

    private void Play(FireVoices voices, FireGrid grid, Vector3 listener)
    {
        float elapsed = Math.Min(Time.unscaledDeltaTime, .1f);
        _cooldown -= elapsed;
        if (_burst is { } origin) voices.Spray(origin, listener);
        if (_cooldown <= 0 && _coughs.Count != 0)
        {
            var nearest = _coughs[0];
            foreach (var p in _coughs)
                if ((listener - p).sqrMagnitude < (listener - nearest).sqrMagnitude) nearest = p;
            if (voices.Cough(nearest, listener)) _cooldown = 2.4f;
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
                voices.MoveTo(new Vector3(x + .5f, z + .5f, y + .5f));
                _target = scene.Mix(_wind.CurrentWind.Strength);
            }
            else if (KindlingCue.NearestGlow(_runtime.Kindling.Active, grid, listener) is { } ember)
            {
                voices.MoveTo(ember);
                _target = new(.09f, 0, 0);
            }
        }
        voices.FadeTo(_target, elapsed);
    }

    private void Reset()
    {
        _voices?.Stop();
        _source = null;
        _fires.Reset(default);
        _coughs.Clear();
        _burst = null;
        _target = default;
        _cooldown = _untilListen = 0;
        _paused = false;
    }

    public void Unload()
    {
        _runtime.CompletedFireTick -= Observe;
        _runtime.Cough -= Hear;
        Reset();
        _voices?.Destroy();
        _voices = null;
        _generating = null;
    }
}
