"""Match delayed Unity timing samples to the native tick and the first Present call after rendering."""
from bisect import bisect_right
from collections import defaultdict
from dataclasses import dataclass
from itertools import pairwise
from math import isfinite
from statistics import median

from recording import require


@dataclass(frozen=True)
class Timing:
    retrieved: int
    start: int
    present: int
    frame_ms: float
    wait_ms: float
    render_ms: float
    gpu_ms: float


def align(native, timings):
    header, *samples = native.splitlines()
    clock = int(header.split()[1])
    label, *rows = timings.splitlines()
    hz = int(label.split()[1])
    require(clock > 0 and hz > 0 and len(rows) == len(samples) > 1, "Missing frame timings or invalid clock")
    data = []
    updates = []
    for sample, row in zip(samples, rows):
        frame, update = map(int, sample.split()[:2])
        number, start, present, *costs = row.split()
        require(len(costs) == 4, "Incomplete frame timing")
        point = Timing(int(number), int(start), int(present), *map(float, costs))
        require(point.retrieved == frame and (not data or frame == data[-1].retrieved + 1),
                "Missing or mismatched retrieval frame")
        require(0 < point.start <= point.present and isfinite(point.frame_ms) and point.frame_ms > 0 and
                0 <= point.wait_ms <= point.frame_ms and isfinite(point.render_ms) and point.render_ms >= 0 and
                isfinite(point.gpu_ms) and point.gpu_ms > 0, "Invalid Unity frame timing")
        data.append(point)
        updates.append(update)

    # The Mac player can report one Hz below a nanosecond clock. Even
    # that error accumulates over the entire uptime. Require exact proof
    # from every frame duration, independently of the Update timestamps.
    if hz == 999_999_999 and all(a.frame_ms == (b.start - a.start) / 1_000_000 for a, b in pairwise(data)):
        hz = 1_000_000_000

    for a, b in pairwise(data):
        require(a.start < b.start and a.present < b.present and
                abs((b.start - a.start) * 1000 / hz - a.frame_ms) < 0.001, "Discontinuous Unity timings")

    # The two CPU clocks must agree throughout the sweep. Measured callbacks
    # must land inside consecutive intervals, including those without ticks.
    # The boundaries are integers. Do not round up into the next frame.
    updates = [stamp * hz // clock for stamp in updates]
    first = bisect_right([r.start for r in data], updates[0]) - 1
    require(0 <= first < len(data) - 1, "Unaligned CPU clocks")
    for update, a, b in zip(updates, data[first:], data[first + 1:]):
        if not a.start <= update < b.start:
            raise ValueError(f"Recorder update outside aligned frame {a.retrieved - first} "
                             f"(offset {update - a.start}, duration {b.start - a.start} at {hz} Hz)")
    return data, first, hz, clock


@dataclass(frozen=True)
class CpuFrame:
    duration_ms: float
    update_ms: float


def aligned_cpu_frames(native, timings):
    """Align frame duration and Update offset to the recorder, omitting the delayed tail."""
    data, delay, hz, clock = align(native, timings)
    updates = (int(row.split()[1]) for row in native.splitlines()[1:])
    return [CpuFrame(frame.frame_ms, (stamp * hz - frame.start * clock) * 1000 / (hz * clock))
            for stamp, frame in zip(updates, data[delay:])]


@dataclass(frozen=True)
class Bracket:
    tick: int
    timing: Timing
    gap: float
    offset: int
    following: float | None
    prior_wait_ms: float
    to_end_ms: float
    after_end_ms: float


def brackets(native, timings, phases):
    data, delay, hz, clock = align(native, timings)
    calls = [r.present for r in data]
    samples = [tuple(map(int, line.split())) for line in phases.splitlines()]
    require(all(len(row) == 8 for row in samples), "Presentation requires frame tail stamps")
    for i, (tick, _, _, _, _, frame, _, end) in enumerate(samples):
        if tick <= 2 or tick % 96 == 0:
            continue  # Startup, speed changes and the incomplete final tick.
        index = frame - data[0].retrieved + delay
        require(0 < index < len(data) - 1, "Missing delayed tick timing")
        timing = data[index]
        end_stamp = end * hz // clock
        require(timing.start <= end_stamp < data[index + 1].start, "Frame end outside aligned frame")
        # Present can belong to an earlier frame. Associate the gap by
        # timestamp, without assuming how deeply rendering was queued.
        after = bisect_right(calls, end_stamp)
        require(0 < after < len(calls), "No Present calls bracketing frame end")
        # Both calls must precede the next singleton, even if that tick
        # is omitted from the report. Compare clocks without rounding.
        following = None
        if (after + 1 < len(calls) and i + 1 < len(samples)
                and samples[i + 1][0] == tick + 1
                and calls[after + 1] * clock < samples[i + 1][1] * hz):
            following = (calls[after + 1] - calls[after]) * 1000 / hz
        # Preserve sub-tick precision when splitting the CPU interval. The
        # Present calls above need not belong to this CPU frame.
        to_end = (end * hz - timing.start * clock) * 1000 / (hz * clock)
        after_end = (data[index + 1].start * clock - end * hz) * 1000 / (hz * clock)
        yield Bracket(tick, timing, (calls[after] - calls[after - 1]) * 1000 / hz, after - index,
                      following, data[index - 1].wait_ms, to_end, after_end)


def measurements(native, timings, phases):
    """Single-gap readings for per-tick comparisons with prior replays."""
    for row in brackets(native, timings, phases):
        yield row.tick, row.timing, row.gap, row.offset


def present_pairs(group):
    pairs = [r for r in group if r.following is not None]
    slow = [r for r in pairs if r.gap >= 25]

    def duration(rows):
        return round(median(r.gap + r.following for r in rows), 3) if rows else None

    return dict(count=len(pairs), medianMs=duration(pairs), firstOver25=len(slow),
                medianGapAfterLongMs=round(median(r.following for r in slow), 3) if slow else None,
                medianPairStartingLongMs=duration(slow))


def read(folder):
    require((folder / "presentation").read_text() == "1", "Unknown presentation protocol")
    return list(brackets((folder / "native.tsv").read_text(), (folder / "presentation.tsv").read_text(),
                         (folder / "phases.tsv").read_text()))


def summarize(rows, phases):
    groups = []
    for speed in (1, 2, 3):
        for due in (False, True):
            group = [r for r in rows if phases[r.tick - 1]["speed"] == speed and phases[r.tick - 1]["due"] == due]
            groups.append(dict(speed=speed, due=due, **summarize_group(group)))
    return groups


def summarize_group(group):
    frames = [r.timing for r in group]
    return dict(count=len(group),
                cpuFrameOver25=sum(f.frame_ms >= 25 for f in frames),
                presentGapOver25=sum(r.gap >= 25 for r in group),
                bothOver25=sum(r.timing.frame_ms >= 25 and r.gap >= 25 for r in group),
                earlierFramePresent=sum(r.offset < 0 for r in group),
                medianPresentGapMs=round(median(r.gap for r in group), 3),
                medianWaitMs=round(median(f.wait_ms for f in frames), 3),
                medianRenderMs=round(median(f.render_ms for f in frames), 3),
                medianGpuMs=round(median(f.gpu_ms for f in frames), 3),
                presentPairs=present_pairs(group))


def compare_frames(previous, current, deltas):
    """Pair before grouping so a slower callback and a shorter tail can offset each other."""
    pairs = defaultdict(list)
    crossings = defaultdict(list)
    for a, b in zip(previous, current, strict=True):
        require(a.tick == b.tick, "Different presentation ticks")
        phase = deltas[a.tick - 1]
        speed, due = phase["speed"], phase["due"]
        change = dict(
            priorFrameWait=b.prior_wait_ms - a.prior_wait_ms,
            tickFrameWait=b.timing.wait_ms - a.timing.wait_ms,
            gpuFrame=b.timing.gpu_ms - a.timing.gpu_ms,
            presentGap=b.gap - a.gap,
            regularToScheduling=phase["regularToScheduling"],
            startToEndCallback=b.to_end_ms - a.to_end_ms,
            endCallbackToNextFrame=b.after_end_ms - a.after_end_ms,
            cpuFrame=b.timing.frame_ms - a.timing.frame_ms)
        pairs[speed, due].append(change)
        if (a.timing.frame_ms >= 25) != (b.timing.frame_ms >= 25):
            slow = "current" if b.timing.frame_ms >= 25 else "previous"
            crossings[speed, due, slow].append(change)

    def summarize_changes(rows):
        return dict(count=len(rows), medianChangeMs={
            k: round(median(row[k] for row in rows), 3) for k in rows[0]
        })

    return dict(
        cpuFramePairs=[dict(speed=speed, due=due, **summarize_changes(rows))
                       for (speed, due), rows in sorted(pairs.items())],
        cpuFrameCrossings=[dict(speed=speed, due=due, slowIn=slow, **summarize_changes(rows))
                           for (speed, due, slow), rows in sorted(crossings.items())])
