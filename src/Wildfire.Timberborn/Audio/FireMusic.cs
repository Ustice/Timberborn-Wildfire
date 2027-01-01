using System.IO;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.Audio;

namespace Wildfire.Timberborn.Audio;

// Optional local score. Fail independently from ambience, alerts and simulation.
public sealed class FireMusic : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly FireAudio _fires;
    private readonly SpeedManager _speed;

    private bool _disabled;
    private Task<ScoreFiles>? _loading;
    private ScorePlayer? _player;
    private readonly FireScore _score = new();

    public FireMusic(TimberbornFireRuntime runtime, FireAudio fires, SpeedManager speed)
    {
        _runtime = runtime;
        _fires = fires;
        _speed = speed;
    }

    public void UpdateSingleton()
    {
        if (_disabled) return;
        try
        {
            _player ??= TryStart();
            if (_player == null) return;
            bool paused = _speed.CurrentSpeed == 0;
            _player.Pause(paused);
            if (paused) return;
            float seconds = Math.Clamp(Time.unscaledDeltaTime, 0, .1f);
            bool sting = _score.Advance(_fires.ActiveCells, _runtime.TakeScoreEvents(), seconds);
            _player.Update(_score.Current, sting, seconds);
            if (_player.FinishedRelief) _score.FinishRelief();
        }
        catch (Exception error)
        {
            Unload();
            Debug.LogWarning("Wildfire music disabled: " + error.Message);
        }
    }

    private ScorePlayer? TryStart()
    {
        if (_loading == null)
        {
            string? root = WildfireBundles.ActiveDirectory;
            if (root == null || !(File.Exists(Path.Combine(root, "Music", "spark.wav")) ||
                                  File.Exists(Path.Combine(root, "Music", "theme.wav"))))
            {
                _disabled = true;
                return null;
            }
            _loading = Task.Run(() => ScoreFiles.Read(Path.Combine(root, "Music")));
        }
        if (!_loading.IsCompleted) return null;
        var files = _loading.GetAwaiter().GetResult();
        _loading = null;

        var native = GameObject.Find("GameMusicPlayer");
        var group = UnityEngine.Resources.FindObjectsOfTypeAll<AudioMixer>()
            .SelectMany(m => m.FindMatchingGroups("Music_Game")).FirstOrDefault(g => g.name == "Music_Game");
        if (!native || !group) throw new InvalidOperationException("Game music unavailable.");
        return new ScorePlayer(native, group, files);
    }

    public void Unload()
    {
        _disabled = true;
        _player?.Dispose();
        _player = null;
        _loading = null;
    }
}
