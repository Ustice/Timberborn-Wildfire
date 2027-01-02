"""Compare callback gaps with Unity frame starts across complete native ticks."""
import argparse
import json
from collections import defaultdict
from dataclasses import dataclass
from itertools import pairwise
from math import floor, isfinite
from pathlib import Path
from statistics import median, quantiles

from frame_clock import FireClock, intervals, recorded_clock
from presentation import aligned_cpu_frames
from recording import require


# Midpoints between the 2-, 3- and 4-refresh intervals at 60 Hz.
# Compare raw Unity durations. Rounding would merge nearby samples.
SEVERE_60HZ_MS = 2500 / 60
FOUR_REFRESH_60HZ_MS = 3500 / 60


@dataclass(frozen=True)
class Window:
    tick: int
    due: bool
    callbacks: tuple[float, ...]
    frames: tuple[float, ...]
    prior_phase: float | None = None
    prior_update_ms: float | None = None
    cpu_frames: tuple[float, ...] = ()

    @property
    def peak(self):
        return max(self.frames)

    @property
    def tick_slow(self):
        return self.frames[0] >= 25

    @property
    def next_slow(self):
        return len(self.frames) > 1 and self.frames[1] >= 25

    @property
    def later_only(self):
        return not self.tick_slow and self.peak >= 25


def measure(trace, unity, end, fire=FireClock(), *, cpu=()):
    gaps = intervals(trace, end=end, local=True, fire=fire)
    samples = [tuple(map(int, row.split())) for row in unity.splitlines()]
    require(len(samples) == len(gaps) + 1, "Missing or extra Unity frames")
    native = trace.splitlines()[1:]
    starts = []
    # The clocks can diverge even with a steady CPU frame duration.
    # Only aligned frame starts establish the callback position.
    phase = [0.0]
    last = 0
    for index, (frame, tick_frame, delta) in enumerate(samples):
        require(frame == int(native[index].split()[0]) and delta > 0, "Invalid Unity frame")
        if index:
            phase.append(phase[-1] + gaps[index - 1].ms - delta / 1000)
        if index and gaps[index - 1].ticks:
            gap = gaps[index - 1]
            require(gap.ticks == 1, "Multiple ticks per frame")
            require(frame - 1 <= tick_frame <= frame and tick_frame > last, "Tick outside callback interval")
            starts.append((index - 1, tick_frame - samples[0][0], gap))
            last = tick_frame
        require(tick_frame == last, "Unexpected tick frame")

    # Tick F consumes time after frame F starts. Unity first reports that
    # interval in F+1. The final tick has no measured end and is excluded.
    result = []
    previous_tick_frame = -1
    for (i, first, gap), (j, stop, _) in zip(starts, starts[1:]):
        callbacks = tuple(row.ms for row in gaps[i:j])
        frames = tuple(samples[k + 1][2] / 1000 for k in range(first, stop))
        # Exclude both tick frames and any incomplete delayed timings.
        before = slice(first - 4, first)
        clear = first - previous_tick_frame > 4
        prior = median(phase[before]) if clear else None
        update = median(f.update_ms for f in cpu[before]) if clear and first <= len(cpu) else None
        durations = tuple(f.duration_ms for f in cpu[first:stop])
        result.append(Window(gap.last, bool(gap.opportunities), callbacks, frames, prior, update, durations))
        previous_tick_frame = first
    return result


def read(folder, end, fire=None):
    if fire is None:
        fire = recorded_clock(folder)
    trace = (folder / "native.tsv").read_text()
    cpu = ()
    if (folder / "presentation").exists():
        cpu = aligned_cpu_frames(trace, (folder / "presentation.tsv").read_text())
    return measure(trace, (folder / "unity.tsv").read_text(), end, fire, cpu=cpu)


def interval_stats(groups):
    peaks = [max(row) for row in groups]
    stats = dict(medianPeakMs=round(median(peaks), 3), over25=sum(t >= 25 for t in peaks),
                 over50=sum(t >= 50 for t in peaks), maxMs=round(max(peaks), 3))
    # Two runs with the same median can differ by a refresh on alternate ticks.
    totals = [sum(row[:6]) for row in groups if len(row) >= 6]
    if totals:
        quartiles = quantiles(totals, method="inclusive") if len(totals) > 1 else totals * 3
        low, middle, high = (round(ms, 3) for ms in quartiles)
        stats["openingSix"] = dict(count=len(totals), p25Ms=low, medianMs=middle, p75Ms=high)
    return stats


def unity_stats(windows):
    # The tick and the next interval can both run long. Only the first
    # slow interval determines which group the window belongs to.
    intervals = interval_stats([w.frames for w in windows])
    next_first = [w for w in windows if w.next_slow and not w.tick_slow]
    slow = [ms for w in windows for ms in w.frames if ms >= 25]
    return dict(**intervals, severe60Hz=sum(w.peak >= SEVERE_60HZ_MS for w in windows),
                tickFrameOver25=sum(w.tick_slow for w in windows),
                nextFrameOver25=sum(w.next_slow for w in windows),
                nextFrameFirstOver25=len(next_first),
                nextFrameFirstWithSlowTickGap=sum(w.callbacks[0] >= 25 for w in next_first),
                laterOnlyOver25=sum(w.later_only for w in windows),
                intervalsOver25=len(slow), excess25Ms=round(sum(ms - 25 for ms in slow), 3))


def first_over_25(windows):
    """Compare the first long interval on each clock within the same native tick."""
    def first(durations):
        return next((i for i, ms in enumerate(durations) if ms >= 25), None)

    # A delayed sample may be missing at the end. A partial CPU window
    # cannot tell us whether only Unity recorded a long interval.
    pairs = [(first(w.cpu_frames), first(w.frames)) for w in windows if len(w.cpu_frames) == len(w.frames)]
    if not pairs:
        return None
    differences = [unity - cpu for cpu, unity in pairs if cpu is not None and unity is not None]
    delays = [gap for gap in differences if gap > 0]
    return dict(count=len(pairs), neither=pairs.count((None, None)),
                cpuOnly=sum(cpu is not None and unity is None for cpu, unity in pairs),
                unityOnly=sum(cpu is None and unity is not None for cpu, unity in pairs),
                sameFrame=differences.count(0), cpuFirst=len(delays),
                unityFirst=sum(gap < 0 for gap in differences),
                medianFramesAfterCpu=median(delays) if delays else None)


def elapsed_60hz(windows):
    """Compare time from the tick frame through the first two and six intervals."""
    for n in (2, 6):
        pairs = [(sum(w.cpu_frames[:n]), sum(w.frames[:n])) for w in windows
                 if len(w.cpu_frames) >= n and len(w.frames) >= n]
        if not pairs:
            break
        threshold = (n + 0.5) * 1000 / 60
        cpu, unity = zip(*pairs)
        yield dict(frames=n, count=len(pairs),
                   medianCpuMs=round(median(cpu), 3), medianUnityMs=round(median(unity), 3),
                   both=sum(min(c, u) >= threshold for c, u in pairs),
                   cpuOnly=sum(c >= threshold > u for c, u in pairs),
                   unityOnly=sum(u >= threshold > c for c, u in pairs))


def summary(windows):
    require(windows, "No complete windows")
    callbacks = interval_stats([w.callbacks for w in windows])
    result = dict(count=len(windows), callbacks=callbacks, unity=unity_stats(windows))
    if clocks := first_over_25(windows):
        result["firstOver25"] = clocks
    if elapsed := list(elapsed_60hz(windows)):
        result["elapsed60Hz"] = elapsed
    return result


def pacing(windows):
    """Use Unity frame starts in one uninterrupted stretch at one speed."""
    elapsed = longest = end_of_slow = 0
    starts = []
    previous = None
    for window in windows:
        require(previous is None or window.tick == previous + 1, "Pacing needs contiguous ticks")
        previous = window.tick
        for duration in window.frames:
            if duration >= 25:
                longest = max(longest, elapsed - end_of_slow)
                starts.append(elapsed)
                end_of_slow = elapsed + duration
            elapsed += duration
    require(elapsed > 0, "Pacing needs recorded frames")
    gaps = [b - a for a, b in zip(starts, starts[1:])]
    return dict(elapsedMs=round(elapsed, 3), intervalsOver25=len(starts),
                over25PerSecond=round(1000 * len(starts) / elapsed, 3),
                medianStartGapMs=round(median(gaps), 3) if gaps else None,
                longestUnder25Ms=round(max(longest, elapsed - end_of_slow), 3))


def steady_pacing(windows):
    """Compare Unity intervals with the local pace between scheduled steps."""
    # Use the recorded microseconds so an exact 1.5× interval counts even
    # when the median falls halfway between two integer samples.
    frames = [(round(ms * 1000), w.due) for w in windows for ms in w.frames]
    baseline = median(us for us, due in frames if not due)
    elapsed = scheduled = 0
    starts = []
    for us, due in frames:
        if us >= 1.5 * baseline:
            starts.append(elapsed)
            scheduled += due
        elapsed += us
    gaps = [b - a for a, b in pairwise(starts)]
    return dict(betweenMedianMs=baseline / 1000, intervalsOver25=sum(us >= 25000 for us, _ in frames),
                spikes=len(starts), scheduledSpikes=scheduled,
                medianSpikeGapMs=round(median(gaps) / 1000, 3) if gaps else None)


def scheduled_shifts(windows):
    """Group windows by the difference between the clocks before the tick."""
    scheduled = [w for w in windows if w.due]
    groups = {"earlier": [], "within5ms": [], "later": []}
    for previous, current in zip(scheduled, scheduled[1:]):
        if previous.prior_phase is None or current.prior_phase is None:
            continue
        shift = round(current.prior_phase - previous.prior_phase, 3)
        band = "earlier" if shift < -5 else "later" if shift > 5 else "within5ms"
        groups[band].append((shift, previous, current))

    result = []
    for band, rows in groups.items():
        if not rows:
            continue
        changes = [b.prior_update_ms - a.prior_update_ms for _, a, b in rows
                   if a.prior_update_ms is not None and b.prior_update_ms is not None]
        stats = dict(shift=band, count=len(rows), medianChangeMs=round(median(s for s, _, _ in rows), 3),
                     **unity_stats([w for _, _, w in rows]))
        if changes:
            stats.update(updatePairs=len(changes), medianUpdateShiftMs=round(median(changes), 3))
        result.append(stats)
    return result


def between_step_pacing(rows):
    """Compare the opening callback gaps with later Unity stalls at one speed."""
    opening = [w.callbacks[0] for w in rows[2:10] if not w.due]
    later = [w for w in rows[10:] if not w.due]
    return dict(openingTicks=len(opening), medianOpeningGapMs=round(median(opening), 3),
                laterTicks=len(later), laterOver25=sum(w.peak >= 25 for w in later))


def by_speed(windows):
    # A speed change can happen in the middle of a window on a boundary
    # tick. Include only the 95 complete windows within each speed.
    require([w.tick for w in windows] == list(range(1, 288)), "Incomplete three-speed recording")
    result = []
    for speed in (1, 2, 3):
        rows = [w for w in windows if (speed - 1) * 96 < w.tick < speed * 96]
        # Keep the full sample and also isolate ticks 3–95 after each speed starts.
        result.append(dict(speed=speed, pacing=pacing(rows), steadyPacing=steady_pacing(rows[2:]),
                           betweenStepPacing=between_step_pacing(rows),
                           scheduledByPriorShift=scheduled_shifts(rows),
                           scheduled=summary([w for w in rows if w.due]),
                           between=summary([w for w in rows if not w.due])))
    return result


@dataclass(frozen=True)
class WindowPair:
    speed: int
    due: bool
    phase_change: float | None
    previous: Window
    current: Window


def complete_pairs(previous, current, deltas, fire=FireClock()):
    """Match whole windows even when the recorder skipped phase instrumentation."""
    require(len(previous) == len(current) == 287, "Incomplete speed sweep")
    require(deltas is None or len(deltas) == 288, "Incomplete speed sweep")
    for tick, (a, b) in enumerate(zip(previous, current), 1):
        due = fire.steps(tick) != fire.steps(tick - 1)
        require(a.tick == b.tick == tick and a.due == b.due == due, "Misaligned phase and frame ticks")
        cost = None
        if deltas is not None:
            change = deltas[tick - 1]
            require(change["due"] == due, "Misaligned phase and frame ticks")
            cost = change["regularToScheduling"]
            require(isfinite(cost), "Invalid phase difference")
        if tick % 96 == 0:
            continue
        yield WindowPair(1 + tick // 96, due, cost, a, b)


def speed_report(pairs, stats):
    by_speed = [dict(speed=s, **stats([p for p in pairs if p.speed == s])) for s in (1, 2, 3)]
    return dict(all=stats(pairs), bySpeed=by_speed)


def fire_periods(pairs):
    """Compare first long frames from each scheduled tick up to the next one."""
    def first_hit(windows):
        for window in windows:
            if window.peak >= 25:
                return "scheduled" if window.due else "between"
        return None

    def stats(rows):
        # A speed change breaks the sequence. The last scheduled tick
        # closes the previous period but has no same-speed end of its own.
        starts = (i for i, row in enumerate(rows) if row.due)
        hits = []
        two_ticks = 0
        for start, stop in pairwise(starts):
            if rows[start].speed != rows[stop].speed:
                continue
            period = rows[start:stop]
            two_ticks += len(period) == 2
            hits.append((first_hit(p.previous for p in period), first_hit(p.current for p in period)))

        return dict(count=len(hits), twoTickPeriods=two_ticks,
                    previousOver25=sum(a is not None for a, b in hits),
                    currentOver25=sum(b is not None for a, b in hits),
                    previousOnlyOver25=sum(a is not None and b is None for a, b in hits),
                    currentOnlyOver25=sum(a is None and b is not None for a, b in hits),
                    scheduledToBetweenOver25=hits.count(("scheduled", "between")),
                    betweenToScheduledOver25=hits.count(("between", "scheduled")))

    return speed_report(pairs, stats)


def severity_60hz(rows):
    """Track peak changes even when both windows crossed 25 ms."""
    def split(window):
        return window.peak < SEVERE_60HZ_MS and sum(ms >= 25 for ms in window.frames) == 2

    def single(window):
        return (SEVERE_60HZ_MS <= window.peak < FOUR_REFRESH_60HZ_MS
                and sum(ms >= 25 for ms in window.frames) == 1)

    return dict(previous=sum(p.previous.peak >= SEVERE_60HZ_MS for p in rows),
                current=sum(p.current.peak >= SEVERE_60HZ_MS for p in rows),
                previousOnly=sum(p.previous.peak >= SEVERE_60HZ_MS > p.current.peak for p in rows),
                currentOnly=sum(p.current.peak >= SEVERE_60HZ_MS > p.previous.peak for p in rows),
                splitToSingle=sum(split(p.previous) and single(p.current) for p in rows),
                singleToSplit=sum(single(p.previous) and split(p.current) for p in rows))


def build_comparison(previous, current, deltas, fire=FireClock()):
    pairs = list(complete_pairs(previous, current, deltas, fire))

    def stats(rows):
        costs = {}
        if deltas is not None:
            costs = dict(medianChangeMs=round(median(p.phase_change for p in rows), 3),
                         faster=sum(p.phase_change < 0 for p in rows))
        return dict(count=len(rows), **costs, severity60Hz=severity_60hz(rows),
                    medianPeakChangeMs=round(median(p.current.peak - p.previous.peak for p in rows), 3),
                    previousOver25=sum(p.previous.peak >= 25 for p in rows),
                    currentOver25=sum(p.current.peak >= 25 for p in rows),
                    previousOnlyOver25=sum(p.previous.peak >= 25 > p.current.peak for p in rows),
                    currentOnlyOver25=sum(p.current.peak >= 25 > p.previous.peak for p in rows),
                    tickToLaterOver25=sum(p.previous.tick_slow and p.current.later_only for p in rows),
                    laterToTickOver25=sum(p.previous.later_only and p.current.tick_slow for p in rows))

    return dict(scheduled=speed_report([p for p in pairs if p.due], stats),
                between=speed_report([p for p in pairs if not p.due], stats),
                firePeriods=fire_periods(pairs))


def peak_windows(pairs):
    """Keep both runs at each speed's worst Unity frame, even between ticks."""
    def reading(window):
        peak = window.peak
        return dict(peakMs=peak, frameOffset=window.frames.index(peak),
                    tickFrameMs=window.frames[0], tickGapMs=round(window.callbacks[0], 3))

    peaks = []
    for speed in (1, 2, 3):
        rows = [p for p in pairs if p.speed == speed]
        control = max(rows, key=lambda p: p.previous.peak)
        wildfire = max(rows, key=lambda p: p.current.peak)
        for pair in rows:
            if pair is control or pair is wildfire:
                peaks.append(dict(speed=speed, tick=pair.current.tick, due=pair.due,
                                  control=reading(pair.previous), wildfire=reading(pair.current)))
    return peaks


def stalls_by_cost(pairs):
    bands = defaultdict(list)
    for pair in pairs:
        if pair.due:
            require(pair.phase_change is not None, "Need phase timings to group by cost")
            bands[floor(pair.phase_change)].append((pair.previous.peak, pair.current.peak))

    return [dict(fromMs=lower, count=len(peaks),
                 controlOnly=sum(a >= 25 > b for a, b in peaks),
                 wildfireOnly=sum(b >= 25 > a for a, b in peaks),
                 both=sum(a >= 25 and b >= 25 for a, b in peaks),
                 neither=sum(a < 25 and b < 25 for a, b in peaks))
            for lower, peaks in sorted(bands.items())]


def paired_sweep(control, wildfire, deltas):
    available = [(root / "unity.tsv").is_file() for root in (control, wildfire)]
    require(available[0] == available[1], "Mixed Unity frame recordings")
    if not available[0]:
        return None  # Earlier recorders only measured callback intervals.
    a, b = read(control, 288), read(wildfire, 288)
    pairs = list(complete_pairs(a, b, deltas))
    return dict(control=by_speed(a), wildfire=by_speed(b), peakWindows=peak_windows(pairs),
                scheduledByAddedMs=stalls_by_cost(pairs), firePeriods=fire_periods(pairs))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("ticks", type=int)
    args = parser.parse_args()
    windows = read(args.trial, args.ticks)
    print(json.dumps({name: summary([w for w in windows if w.due == due])
                      for name, due in (("scheduled", True), ("between", False))}, indent=2))
