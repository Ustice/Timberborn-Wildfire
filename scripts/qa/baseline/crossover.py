"""Compare alternating four-step trials, including retries and frames between fire steps."""
import argparse
import json
import math
import re
from pathlib import Path
from statistics import median

from compare import audit, require
from frame_windows import read


def dispatches(log, ticks, frames):
    require(log.count("BASELINE local origin=") == 1 and
            re.search(rf"^BASELINE complete ticks={ticks} frames={frames}$", log, re.M)
            and "BASELINE failed" not in log, "Incomplete baseline")
    values = []
    for line in log.splitlines():
        if line.startswith("wildfire_timberborn_step_profile "):
            fields = dict(pair.split("=", 1) for pair in line.split()[1:] if "=" in pair)
            duration = float(fields["dispatch_ms"])
            require(int(fields["tick"]) == len(values) + 1 and math.isfinite(duration) and duration >= 0,
                    "Discontinuous step or invalid dispatch time")
            values.append(duration)
    require(len(values) == ticks * 3 // 5, "Expected a dispatch on every scheduled step")
    return values


def compare(windows, durations, warmup=8):
    require(warmup >= 0 and warmup % 4 == 0, "Warmup must end on a four-step boundary")
    for tick, window in enumerate(windows, 1):
        due = tick * 3 // 5 != (tick - 1) * 3 // 5
        require(window.tick == tick and window.due == due, "Unexpected tick placement")
    starts = [i for i, window in enumerate(windows) if window.due]
    # Every third step gets just one native tick. Use whole groups of
    # twelve for the same mix of one- and two-tick periods in each arm.
    # Require a following scheduled frame to close the last period.
    count = (len(starts) - warmup - 1) // 12 * 12
    require(count > 0, "No complete crossover")
    stop = warmup + count
    require(len(durations) >= stop, "Missing dispatch times")
    groups = {"outer": [], "inner": []}
    for i in range(warmup, stop):
        period = windows[starts[i]:starts[i + 1]]
        groups["outer" if i % 4 in (0, 3) else "inner"].append((durations[i], period))

    def stats(rows):
        costs = [cost for cost, _ in rows]
        peaks = [max(t for window in period for t in window.frames) for _, period in rows]
        frames = [t for _, period in rows for window in period for t in window.frames]
        return dict(steps=len(rows), nativeTicks=sum(len(period) for _, period in rows),
                    medianDispatchMs=round(median(costs), 3), meanDispatchMs=round(sum(costs) / len(costs), 3),
                    medianPeakMs=round(median(peaks), 3), periodsOver25=sum(t >= 25 for t in peaks),
                    periodsOver50=sum(t >= 50 for t in peaks), framesOver25=sum(t >= 25 for t in frames),
                    framesOver50=sum(t >= 50 for t in frames), maxMs=round(max(peaks), 3))

    return dict(firstStep=warmup + 1, lastStep=stop, **{name: stats(rows) for name, rows in groups.items()})


def report(folder, ticks, warmup):
    require((folder / "local-trace").exists(), "Expected a single-speed timing trial")
    source = (folder / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", source), "Invalid opening checksum")
    (display, version), gaps = audit(folder, "wildfire", ticks, local_source=source)
    log = (folder / "game.log").read_text()
    result = compare(read(folder, ticks), dispatches(log, ticks, len(gaps) + 1), warmup)
    return dict(display=display, version=version, collectionsInRecording=sum(gap.collections for gap in gaps), **result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("ticks", type=int)
    parser.add_argument("--warmup", type=int, default=8)
    args = parser.parse_args()
    print(json.dumps(report(args.trial, args.ticks, args.warmup), indent=2))
