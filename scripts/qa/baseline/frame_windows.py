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
    callbacks: tuple
    frames: tuple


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

    return dict(count=len(windows), callbacks=stats([w.callbacks for w in windows]),
                unity=stats([w.frames for w in windows]))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("ticks", type=int)
    args = parser.parse_args()
    windows = read(args.trial, args.ticks)
    print(json.dumps({name: summary([w for w in windows if w.due == due])
                      for name, due in (("scheduled", True), ("between", False))}, indent=2))
