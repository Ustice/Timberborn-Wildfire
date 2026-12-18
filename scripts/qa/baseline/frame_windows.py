"""Compare callback gaps with Unity frame starts across complete native ticks."""
import argparse
import json
from dataclasses import dataclass
from pathlib import Path
from statistics import median

from compare import intervals, require


@dataclass(frozen=True)
class Window:
    tick: int
    due: bool
    callbacks: tuple[float, ...]
    frames: tuple[float, ...]


def measure(trace, unity, end):
    gaps = intervals(trace, end=end, local=True)
    samples = [tuple(map(int, row.split())) for row in unity.splitlines()]
    require(len(samples) == len(gaps) + 1, "Missing or extra Unity frames")
    native = trace.splitlines()[1:]
    starts = []
    last = 0
    for index, (frame, tick_frame, delta) in enumerate(samples):
        require(frame == int(native[index].split()[0]) and delta > 0, "Invalid Unity frame")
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
    for (i, first, gap), (j, stop, _) in zip(starts, starts[1:]):
        callbacks = tuple(row.ms for row in gaps[i:j])
        frames = tuple(samples[k + 1][2] / 1000 for k in range(first, stop))
        result.append(Window(gap.last, bool(gap.opportunities), callbacks, frames))
    return result


def read(folder, end):
    return measure((folder / "native.tsv").read_text(), (folder / "unity.tsv").read_text(), end)


def summary(windows):
    require(windows, "No complete windows")

    def stats(values):
        peaks = [max(row) for row in values]
        return dict(medianPeakMs=round(median(peaks), 3), over25=sum(t >= 25 for t in peaks),
                    over50=sum(t >= 50 for t in peaks), maxMs=round(max(peaks), 3))

    # Only Unity samples identify the frame that started with the tick.
    # Count each affected window once, even if later frames also ran long.
    unity = stats([w.frames for w in windows])
    immediate = sum(w.frames[0] >= 25 for w in windows)
    slow = [ms for w in windows for ms in w.frames if ms >= 25]
    unity.update(tickFrameOver25=immediate, laterOnlyOver25=unity["over25"] - immediate,
                 intervalsOver25=len(slow), excess25Ms=round(sum(ms - 25 for ms in slow), 3))
    return dict(count=len(windows), callbacks=stats([w.callbacks for w in windows]), unity=unity)


def by_speed(windows):
    # A speed change can happen in the middle of a window on a boundary
    # tick. Include only the 95 complete windows within each speed.
    require([w.tick for w in windows] == list(range(1, 288)), "Incomplete three-speed recording")
    result = []
    for speed in (1, 2, 3):
        rows = [w for w in windows if (speed - 1) * 96 < w.tick < speed * 96]
        result.append(dict(speed=speed, scheduled=summary([w for w in rows if w.due]),
                           between=summary([w for w in rows if not w.due])))
    return result


def paired_sweep(control, wildfire):
    available = [(root / "unity.tsv").is_file() for root in (control, wildfire)]
    require(available[0] == available[1], "Mixed Unity frame recordings")
    if not available[0]:
        return None  # Earlier recorders only measured callback intervals.
    return dict(control=by_speed(read(control, 288)), wildfire=by_speed(read(wildfire, 288)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("ticks", type=int)
    args = parser.parse_args()
    windows = read(args.trial, args.ticks)
    print(json.dumps({name: summary([w for w in windows if w.due == due])
                      for name, due in (("scheduled", True), ("between", False))}, indent=2))
