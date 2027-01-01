"""Place native singleton callbacks inside separately measured update intervals."""
import argparse
import json
from pathlib import Path
from statistics import median

import presentation
from compare import compare_local, require
from frame_clock import FireClock, intervals, recorded_clock
from frame_windows import build_comparison, paired_sweep, read as read_windows

TIMINGS = ("total", "before", "regularToLate", "lateToScheduling", "after", "regularToScheduling", "buckets")
TAIL_TIMINGS = ("schedulingToLateUpdate", "lateUpdateToEndOfFrame", "endOfFrameToUpdate")


def timings(rows):
    return TIMINGS + TAIL_TIMINGS if TAIL_TIMINGS[0] in rows[0] else TIMINGS


def measure(trace, stamps, fire=FireClock(), *, unity=None):
    header, *rows = trace.splitlines()
    frames = intervals(trace, end=288, local=True, fire=fire)
    frequency = int(header.split()[1])
    updates = [tuple(map(int, row.split()[:2])) for row in rows]
    # The native timer rounds through TimeSpan (100 ns).
    tolerance = max(1, (frequency + 9_999_999) // 10_000_000)

    def ms(duration):
        return duration * 1000 / frequency

    if unity is not None:
        require(len(unity) == len(updates), "Missing or extra Unity frames")
    samples = iter(stamps.splitlines())
    result = []
    for i, frame in enumerate(frames):
        if not frame.ticks:
            continue
        require(frame.ticks == 1, "Multiple native ticks in one update")
        number, start = updates[i]
        _, end = updates[i + 1]
        sample = next(samples, None)
        require(sample, "Missing singleton stamps")
        tick, regular, late, schedule, native, *tail = map(int, sample.split())
        require(tick == frame.last, "Mismatched singleton tick")
        require(start <= regular <= late <= schedule <= end, "Stamps outside native tick or out of order")

        require(0 < native <= end - start + tolerance and schedule - regular <= native + tolerance,
                "Native bucket duration does not enclose the singleton pass")

        result.append(dict(speed=1 + frame.first // 96, due=bool(frame.opportunities),
                           collections=frame.collections, total=frame.ms,
                           before=ms(regular - start), regularToLate=ms(late - regular),
                           lateToScheduling=ms(schedule - late), after=ms(end - schedule),
                           regularToScheduling=ms(schedule - regular), buckets=ms(native)))
        # Earlier pairs only recorded the singleton pass and bucket timer.
        if tail:
            require(len(tail) == 3 and tail[0] == number, "Mismatched frame tail")
            # The next Update reports the tick that just finished. Its
            # frame must agree with the end callback, even at constant FPS.
            if unity is not None:
                _, tick_frame, _ = map(int, unity[i + 1].split())
                require(tick_frame == number, "Mismatched Unity and phase tick frames")
            _, late_update, rendered = tail
            require(schedule <= late_update <= rendered <= end, "Unordered frame tail")
            result[-1].update(schedulingToLateUpdate=ms(late_update - schedule),
                              lateUpdateToEndOfFrame=ms(rendered - late_update),
                              endOfFrameToUpdate=ms(end - rendered))
    require(next(samples, None) is None, "Extra singleton stamps")
    require(all(row.keys() == result[0].keys() for row in result), "Mixed frame tail recordings")
    return result


def read(folder, fire=None):
    if fire is None:
        fire = recorded_clock(folder)
    require((folder / "tick-phases").read_text() == "1", "Expected tick phase recording")
    unity = folder / "unity.tsv"
    return measure((folder / "native.tsv").read_text(), (folder / "phases.tsv").read_text(), fire,
                   unity=unity.read_text().splitlines() if unity.exists() else None)


def differences(control, wildfire):
    # Both traces must have exactly one sample per native tick, in order.
    require(len(control) == len(wildfire) == 288, "Expected complete speed sweeps")
    require(all(a["due"] == b["due"] and a["speed"] == b["speed"] for a, b in zip(control, wildfire)),
            "Different phase schedules")
    keys = timings(control)
    require(keys == timings(wildfire), "Mixed frame tail recordings")
    return [dict(speed=a["speed"], due=a["due"], **{
        key: b[key] - a[key] for key in keys
    }) for a, b in zip(control, wildfire)]


def peak_ticks(control, wildfire):
    """Compare each side's slowest tick interval with the very same tick on the other side."""
    def reading(row):
        return dict(totalMs=round(row["total"], 3), regularToSchedulingMs=round(row["regularToScheduling"], 3),
                    collections=row["collections"])

    result = []
    for speed in (1, 2, 3):
        indices = [i for i, row in enumerate(control) if row["speed"] == speed]
        control_peak = max(indices, key=lambda i: control[i]["total"])
        wildfire_peak = max(indices, key=lambda i: wildfire[i]["total"])
        for i in sorted({control_peak, wildfire_peak}):
            result.append(dict(speed=speed, tick=i + 1, due=control[i]["due"],
                               control=reading(control[i]), wildfire=reading(wildfire[i])))
    return result


def summarize(rows):
    result = []
    for speed in (1, 2, 3):
        for due in (False, True):
            group = [r for r in rows if r["speed"] == speed and r["due"] == due]
            medians = {key: round(median(r[key] for r in group), 3) for key in timings(rows)}
            result.append(dict(speed=speed, due=due, count=len(group), mediansMs=medians))
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("wildfire", type=Path)
    parser.add_argument("--previous", type=Path, help="Compare a second Wildfire replay against the same control")
    args = parser.parse_args()
    summary = compare_local(args.control, args.wildfire)
    a, b = read(args.control), read(args.wildfire)
    deltas = differences(a, b)
    summary["phases"] = dict(control=summarize(a), wildfire=summarize(b), paired=summarize(deltas),
                             peakTicks=peak_ticks(a, b))
    windows = paired_sweep(args.control, args.wildfire, deltas)
    if windows is not None:
        summary["frameWindows"] = windows
    current_frames = presentation.read(args.wildfire) if (args.wildfire / "presentation").exists() else None
    if current_frames is not None:
        control_frames = presentation.read(args.control)
        summary["presentation"] = dict(control=presentation.summarize(control_frames, a),
                                       wildfire=presentation.summarize(current_frames, b))
        if windows is not None:
            windows["cpuFrameCrossings"] = presentation.crossings(control_frames, current_frames, deltas)
    if args.previous is not None:
        prior = compare_local(args.control, args.previous)
        previous = read(args.previous)
        require(windows is not None and (args.previous / "unity.tsv").is_file(),
                "Build comparison requires Unity frame recordings")
        changes = differences(previous, b)
        summary["collectionGaps"]["previous"] = prior["collectionGaps"]["wildfire"]
        comparison = build_comparison(read_windows(args.previous, 288), read_windows(args.wildfire, 288), changes)
        if current_frames is not None:
            prior_frames = presentation.read(args.previous)
            summary["presentation"]["previous"] = presentation.summarize(prior_frames, previous)
            comparison["cpuFrameCrossings"] = presentation.crossings(prior_frames, current_frames, changes)
        summary["changeFromPrevious"] = comparison
    print(json.dumps(summary, indent=2))
