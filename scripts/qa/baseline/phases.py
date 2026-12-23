"""Place native singleton callbacks inside separately measured update intervals."""
import argparse
import json
from pathlib import Path
from statistics import median

from compare import compare_local, intervals, require
from frame_windows import build_comparison, paired_sweep, read as read_windows

TIMINGS = ("total", "before", "regularToLate", "lateToScheduling", "after", "regularToScheduling", "buckets")


def measure(trace, stamps):
    header, *rows = trace.splitlines()
    frames = intervals(trace, end=288, local=True)
    frequency = int(header.split()[1])
    times = [int(row.split()[1]) for row in rows]
    # The native timer rounds through TimeSpan (100 ns).
    tolerance = max(1, (frequency + 9_999_999) // 10_000_000)

    def ms(duration):
        return duration * 1000 / frequency

    samples = iter(stamps.splitlines())
    result = []
    for frame, start, end in zip(frames, times, times[1:]):
        if not frame.ticks:
            continue
        require(frame.ticks == 1, "Multiple native ticks in one update")
        sample = next(samples, None)
        require(sample, "Missing singleton stamps")
        tick, regular, late, schedule, native = map(int, sample.split())
        require(tick == frame.last, "Mismatched singleton tick")
        require(start <= regular <= late <= schedule <= end, "Stamps outside native tick or out of order")

        require(0 < native <= end - start + tolerance and schedule - regular <= native + tolerance,
                "Native bucket duration does not enclose the singleton pass")

        result.append(dict(speed=1 + frame.first // 96, due=bool(frame.opportunities),
                           collections=frame.collections, total=frame.ms,
                           before=ms(regular - start), regularToLate=ms(late - regular),
                           lateToScheduling=ms(schedule - late), after=ms(end - schedule),
                           regularToScheduling=ms(schedule - regular), buckets=ms(native)))
    require(next(samples, None) is None, "Extra singleton stamps")
    return result


def read(folder):
    require((folder / "tick-phases").read_text() == "1", "Expected tick phase recording")
    return measure((folder / "native.tsv").read_text(), (folder / "phases.tsv").read_text())


def differences(control, wildfire):
    # Both traces must have exactly one sample per native tick, in order.
    require(len(control) == len(wildfire) == 288, "Expected complete speed sweeps")
    return [dict(speed=a["speed"], due=a["due"], **{
        key: b[key] - a[key] for key in TIMINGS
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
            medians = {key: round(median(r[key] for r in group), 3) for key in TIMINGS}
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
    if args.previous is not None:
        compare_local(args.control, args.previous)
        require(windows is not None and (args.previous / "unity.tsv").is_file(),
                "Build comparison requires Unity frame recordings")
        summary["changeFromPrevious"] = build_comparison(
            read_windows(args.previous, 288), read_windows(args.wildfire, 288), differences(read(args.previous), b))
    print(json.dumps(summary, indent=2))
