using UnityEngine;
using UnityEngine.Audio;

namespace Wildfire.Timberborn.Audio;

// Unity objects stay on the main thread. Only the plain mono sample buffers
// are produced on a worker, before the first upload to Unity.
internal sealed record FireClips(float[] Crackle, float[] Roar, float[] Gust, float[] Spray, float[] Cough)
{
    internal static FireClips Generate() => new(FireSounds.Crackle(), FireSounds.Roar(),
        FireSounds.Gust(), FireSounds.Spray(), FireSounds.Cough());
}

internal sealed class FireVoices
{
    private readonly List<AudioSource> _voices = new(5);
    private readonly AudioSource _crackle, _roar, _gust, _spray, _cough;
    private FireMix _mix;

    internal FireVoices(AudioMixerGroup group, FireClips samples)
    {
        try
        {
            _crackle = Add(group, "Crackle", samples.Crackle, FireAmbience.Range, true);
            _roar = Add(group, "Roar", samples.Roar, FireAmbience.Range, true);
            _gust = Add(group, "Gust", samples.Gust, FireAmbience.Range, true);
            _spray = Add(group, "Spray", samples.Spray, 18);
            _cough = Add(group, "Cough", samples.Cough, 12);
        }
        catch
        {
            Destroy();
            throw;
        }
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

    internal void MoveTo(Vector3 position) =>
        _crackle.transform.position = _roar.transform.position = _gust.transform.position = position;

    internal void FadeTo(FireMix target, float elapsed)
    {
        var next = _mix.Toward(target, elapsed);
        if (next == _mix) return;
        _crackle.volume = next.Crackle;
        _roar.volume = next.Roar;
        _gust.volume = next.Gust;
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

    internal void Spray(Vector3 point, Vector3 listener) => Trigger(_spray, point, listener);
    internal bool Cough(Vector3 point, Vector3 listener) => Trigger(_cough, point, listener);

    private static bool Trigger(AudioSource source, Vector3 point, Vector3 listener)
    {
        float distance = Vector3.Distance(point, listener);
        if (source.isPlaying || distance >= source.maxDistance) return false;
        source.transform.position = point;
        source.Play();
        Trace(source.clip.name + " distance=" + distance.ToString("F1"));
        return true;
    }

    internal void SetPaused(bool paused)
    {
        foreach (var voice in _voices)
            if (paused) voice.Pause(); else voice.UnPause();
    }

    internal void Stop()
    {
        foreach (var voice in _voices)
            if (voice != null) voice.Stop();
        _mix = default;
    }

    internal void Destroy()
    {
        foreach (var voice in _voices)
        {
            if (voice == null) continue;
            UnityEngine.Object.Destroy(voice.clip);
            UnityEngine.Object.Destroy(voice.gameObject);
        }
        _voices.Clear();
    }

    [System.Diagnostics.Conditional("WILDFIRE_STAGE_TRACE")]
    [System.Diagnostics.Conditional("WILDFIRE_VERIFY_PROJECTION")]
    internal static void Trace(string text) => Debug.Log("wildfire_audio " + text);
}
