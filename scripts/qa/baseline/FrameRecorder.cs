using System;
using System.Diagnostics;
using System.IO;
using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.Bots;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace Wildfire.Research;

[Context("Game")]
public sealed class RecorderConfiguration : Configurator
{
    protected override void Configure()
    {
        if (File.Exists(Path.Combine(GroveDrill.Directory, "tick-phases")))
            Bind<TickPhases>().AsSingleton();
        Bind<FrameRecorder>().AsSingleton();
    }
}

// Compiled without a reference to either Wildfire DLL. Identical game clock in both arms.
public sealed class FrameRecorder(GameLoader loader, SpeedManager speed, IDayNightCycle clock,
    WorkingHoursManager hours, BeaverPopulation beavers, BotPopulation bots)
    : IUpdatableSingleton, ITickableSingleton, ILateTickable
{
    private const int Capacity = 60000;
    private readonly (int Frame, long Time, int Ticks, int Clock, bool Work, int Gc)[] _samples =
        new (int, long, int, int, bool, int)[Capacity];
    // Update callbacks can move within a frame. Unity supplies the duration
    // since the previous frame started, independent of callback order.
    private readonly (int TickFrame, int DeltaUs)[] _unity = new (int, int)[Capacity];
    private readonly FramePresentation _presentation = File.Exists(Path.Combine(GroveDrill.Directory, "presentation"))
        ? new FramePresentation(Capacity) : null;
    private int _lastTickFrame;
    private const int Segment = 96;
    private readonly (bool Local, bool Sweep, int End) _trial = ReadTrial();
    // One opening count and one per late tick. The native getters read list counts.
    private readonly (int Adults, int Children, int Bots)[] _population = new (int, int, int)[3 * Segment + 1];
    internal TickPhases Phases { private get; set; }
    private int _requested;
    private (int Sync, int Target) _pacing;
    private (int Width, int Height, float Scale) _display;
    private int _origin = 452 * 768 + 351;
    private int _frames, _count, _ticks;
    private bool _done;

    private readonly TickBudget _budget = File.Exists(Path.Combine(GroveDrill.Directory, "tick-budget"))
        ? new TickBudget() : null;

    private static (bool Local, bool Sweep, int End) ReadTrial()
    {
        string directory = GroveDrill.Directory;
        if (File.Exists(Path.Combine(directory, "speed-sweep")))
            return (Local: true, Sweep: true, End: 3 * Segment);
        if (!File.Exists(Path.Combine(directory, "local-source")))
        {
            int ticks = File.Exists(Path.Combine(directory, "startup")) ? 30 : 1185;
            return (Local: false, Sweep: false, End: ticks);
        }

        string audit = Path.Combine(directory, "local-verify");
        if (!File.Exists(audit)) return (Local: true, Sweep: false, End: 240);
        string requested = File.ReadAllText(audit);
        int end = requested == "trial" ? 30 : int.Parse(requested, System.Globalization.CultureInfo.InvariantCulture);
        return (Local: true, Sweep: false, End: end);
    }

    private void CountResidents() =>
        _population[_ticks] = (beavers.NumberOfAdults, beavers.NumberOfChildren, bots.NumberOfBots);

    public void Tick()
    {
        _lastTickFrame = Time.frameCount;
        _ticks++;
        Phases?.Late(_ticks);
        if (_trial.Local && _ticks < _population.Length) CountResidents();
        if (_budget is not null && _count > 0 && !_done) _budget.Measure(_ticks);
    }

    public void UpdateSingleton()
    {
        if (_done || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (_frames == 0) Phases?.Begin();
            bool measuring = ++_frames >= 90;
            _presentation?.Sample(measuring);
            if (!measuring) { speed.ChangeSpeed(0); return; }
            _budget?.Continue();
            var now = Stopwatch.GetTimestamp();
            if (Phases?.TryFinishFrame() == false) throw MultipleTicks(now);
            int absolute = checked(clock.DayNumber * 768 + (int)Math.Round(clock.DayProgress * 768));
            if (_trial.Local && _count == 0) _origin = absolute;
            int time = absolute - _origin;
            // The live render scale and frame cap can differ from the launch settings.
            var pacing = (QualitySettings.vSyncCount, Application.targetFrameRate);
            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var display = (Screen.width, Screen.height, pipeline.renderScale);
            if (_count == 0)
            {
                if (time != 0 || _ticks != 0) throw new InvalidDataException("Unexpected opening tick");
                _pacing = pacing;
                if (_pacing.Sync == 0 || _pacing.Target != -1) Debug.Log($"CAP target={_pacing.Target}");
                _display = display;
                Debug.Log(FormattableString.Invariant(
                    $"BASELINE start {_display.Width}x{_display.Height} vsync={_pacing.Sync} renderScale={_display.Scale:R}"));
                if (_trial.Local)
                {
                    Debug.Log($"BASELINE local origin={_origin} speed=1");
                    CountResidents();
                }
                _requested = _trial.Local ? 1 : 3;
                speed.ChangeSpeed(_requested);
                now = Stopwatch.GetTimestamp();
            }
            else if (_pacing != pacing) throw new InvalidDataException("VSync or frame target changed during recording");
            else if (_display != display) throw new InvalidDataException("Render scale or display changed during recording");
            else if (_trial.Local && speed.CurrentSpeed != _requested) throw new InvalidDataException("Unexpected active game speed");
            if (_count == _samples.Length || now - _samples[0].Time > 720L * Stopwatch.Frequency && _count > 0)
                throw new TimeoutException("Frame trial stalled");
            _unity[_count] = (_lastTickFrame, (int)Math.Round(Time.unscaledDeltaTime * 1_000_000d));
            _samples[_count++] = (Time.frameCount, now, _ticks, time, hours.AreWorkingHours, GC.CollectionCount(GC.MaxGeneration));
            if (_trial.Sweep && _requested < 3 && _ticks >= Segment * _requested)
                speed.ChangeSpeed(++_requested);
            if (_ticks < _trial.End) return;
            _done = true;
            speed.ChangeSpeed(0);
            Write();
            if (_trial.Local) WritePopulation();
            _budget?.Write();
            Phases?.Write(_ticks);
            _presentation?.Write();
            Debug.Log($"BASELINE complete ticks={_ticks} frames={_count}");
        }
        catch (Exception e)
        {
            _done = true;
            Debug.LogError("BASELINE failed " + e);
        }
        if (_done) Application.Quit();
    }

    // Catch-up can span several updates. Look back only on rejection,
    // using the same timestamps and collection counts as a valid run.
    private InvalidDataException MultipleTicks(long now)
    {
        const string message = "Multiple native ticks in one update";
        if (_count == 0) return new(message);
        int collections = GC.CollectionCount(GC.MaxGeneration);
        var last = _samples[_count - 1];
        double gap = (now - last.Time) * 1000d / Stopwatch.Frequency;
        string detail = FormattableString.Invariant(
            $"ticks={last.Ticks + 1}..{_ticks} gap_ms={gap:F3} collections={collections - last.Gc}");
        if (_count < 2) return new($"{message} {detail}");
        var prior = _samples[_count - 2];
        double previous = (last.Time - prior.Time) * 1000d / Stopwatch.Frequency;
        detail += FormattableString.Invariant(
            $" previous_ms={previous:F3} previous_collections={last.Gc - prior.Gc}");

        int peak = 1;
        for (int i = 2; i < _count; i++)
            if (Interval(i) > Interval(peak)) peak = i;
        double longest = Interval(peak) * 1000d / Stopwatch.Frequency;
        int collected = _samples[peak].Gc - _samples[peak - 1].Gc;
        return new(FormattableString.Invariant(
            $"{message} {detail} prior_peak_ms={longest:F3} updates_ago={_count - peak} peak_collections={collected}"));

        long Interval(int i) => _samples[i].Time - _samples[i - 1].Time;
    }

    private void WritePopulation()
    {
        if (_ticks != _trial.End || _ticks >= _population.Length) throw new InvalidDataException("Missed population endpoint");
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "population.tsv"));
        for (int tick = 0; tick <= _ticks; tick++)
        {
            var p = _population[tick];
            file.WriteLine($"{tick}\t{p.Adults}\t{p.Children}\t{p.Bots}");
        }
        Debug.Log($"BASELINE population samples={_ticks + 1}");
    }

    private void Write()
    {
        using var unity = new StreamWriter(Path.Combine(GroveDrill.Directory, "unity.tsv"));
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "native.tsv"));
        file.WriteLine($"frequency\t{Stopwatch.Frequency}");
        for (int i = 0; i < _count; i++)
        {
            var s = _samples[i];
            unity.WriteLine($"{s.Frame}\t{_unity[i].TickFrame}\t{_unity[i].DeltaUs}");
            file.WriteLine($"{s.Frame}\t{s.Time}\t{s.Ticks}\t{s.Clock}\t{(s.Work ? 1 : 0)}\t{s.Gc}");
        }
    }
}
