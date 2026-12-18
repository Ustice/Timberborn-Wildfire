"""Compare alternating four-step trials, including retries and frames between fire steps."""
import argparse
import base64
import json
import math
import re
import struct
import zipfile
from dataclasses import dataclass
from pathlib import Path
from statistics import median

from compare import FireClock, audit, require
from frame_windows import read


def saved_clock(path):
    """Read the owned snapshot header only. The archive audit still pins the complete file."""
    with zipfile.ZipFile(path) as archive:
        runtime = json.loads(archive.read("world.json"))["Singletons"]["WildfireRuntime"]
    phase = runtime["FirePhaseTicks"]
    require(type(phase) is int and 0 <= phase < 10_000_000, "Invalid saved phase")
    header = re.match(r"WF\t2\r?\nOWNED\t([a-zA-Z0-9/+]{32})", runtime["Snapshot"])
    require(header, "Expected a saved owned simulation")
    envelope, version, _, _, _, step = struct.unpack("<6I", base64.b64decode(header[1], validate=True))
    require((envelope, version) == (4, 1), "Unknown saved clock format")
    # Native ticks add three whole units. A sub-unit remainder can never
    # move a dispatch across a tick boundary at the standard cadence.
    return FireClock(step, phase // 2_000_000)


def dispatches(log, ticks, frames, fire=FireClock()):
    require(log.count("BASELINE local origin=") == 1 and
            re.search(rf"^BASELINE complete ticks={ticks} frames={frames}$", log, re.M)
            and "BASELINE failed" not in log, "Incomplete baseline")
    values = []
    for line in log.splitlines():
        if line.startswith("wildfire_timberborn_step_profile "):
            fields = dict(pair.split("=", 1) for pair in line.split()[1:] if "=" in pair)
            duration = float(fields["dispatch_ms"])
            require(int(fields["tick"]) == fire.saved_step + len(values) + 1 and math.isfinite(duration) and duration >= 0,
                    "Discontinuous step or invalid dispatch time")
            values.append(duration)
    require(len(values) == fire.steps(ticks), "Expected a dispatch on every scheduled step")
    return values


@dataclass(frozen=True)
class Period:
    cost: float
    ticks: int
    frames: tuple[float, ...]

    @property
    def peak(self):
        return max(self.frames)


def phase_pairs(rows):
    # Six steps span ten native ticks. This preserves the three-step clock
    # phase and reverses the ABBA arm. In each complete block both arms
    # go first three times. Never select on cost or successful reuse.
    for start in range(0, len(rows), 12):
        for i in range(start, start + 6):
            a, b = rows[i], rows[i + 6]
            yield (a, b) if i % 4 in (0, 3) else (b, a)


def paired(pairs):
    differences = [outer.cost - inner.cost for outer, inner in pairs]
    return dict(pairs=len(differences), medianOuterMinusInnerMs=round(median(differences), 3),
                outerFaster=sum(d < 0 for d in differences), innerFaster=sum(d > 0 for d in differences),
                outerOnlyOver25=sum(a.peak >= 25 > b.peak for a, b in pairs),
                innerOnlyOver25=sum(b.peak >= 25 > a.peak for a, b in pairs))


def compare(windows, durations, warmup=8, fire=FireClock()):
    require(warmup >= 0 and warmup % 4 == 0, "Warmup must end on a four-step boundary")
    for tick, window in enumerate(windows, 1):
        due = fire.steps(tick) != fire.steps(tick - 1)
        require(window.tick == tick and window.due == due, "Unexpected tick placement")
    starts = [i for i, window in enumerate(windows) if window.due]
    # Every third step gets just one native tick. Use whole groups of
    # twelve for the same mix of one- and two-tick periods in each arm.
    # Require a following scheduled frame to close the last period.
    count = (len(starts) - warmup - 1) // 12 * 12
    require(count > 0, "No complete crossover")
    stop = warmup + count
    require(len(durations) >= stop, "Missing dispatch times")
    rows = []
    for i in range(warmup, stop):
        period = windows[starts[i]:starts[i + 1]]
        rows.append(Period(durations[i], len(period), tuple(t for window in period for t in window.frames)))

    def stats(group):
        costs = [row.cost for row in group]
        peaks = [row.peak for row in group]
        frames = [t for row in group for t in row.frames]
        return dict(steps=len(group), nativeTicks=sum(row.ticks for row in group),
                    dispatchFramesOver25=sum(row.frames[0] >= 25 for row in group),
                    medianDispatchMs=round(median(costs), 3), meanDispatchMs=round(sum(costs) / len(costs), 3),
                    medianPeakMs=round(median(peaks), 3), periodsOver25=sum(t >= 25 for t in peaks),
                    periodsOver50=sum(t >= 50 for t in peaks), framesOver25=sum(t >= 25 for t in frames),
                    framesOver50=sum(t >= 50 for t in frames), maxMs=round(max(peaks), 3))

    pairs = list(phase_pairs(rows))
    outer, inner = zip(*pairs)
    return dict(firstStep=warmup + 1, lastStep=stop, outer=stats(outer), inner=stats(inner), paired=paired(pairs))



def report(folder, ticks, warmup, resume=False):
    require((folder / "local-trace").exists(), "Expected a single-speed timing trial")
    source = (folder / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", source), "Invalid opening checksum")
    fire = saved_clock(folder / "copy" / (folder.name + ".timber")) if resume else FireClock()
    (display, version), gaps = audit(folder, "wildfire", ticks, local_source=source, fire=fire)
    log = (folder / "game.log").read_text()
    result = compare(read(folder, ticks, fire), dispatches(log, ticks, len(gaps) + 1, fire), warmup, fire)
    return dict(display=display, version=version, collectionsInRecording=sum(gap.collections for gap in gaps), **result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("ticks", type=int)
    parser.add_argument("--warmup", type=int, default=8)
    parser.add_argument("--resume", action="store_true", help="Use the recorded settlement’s saved Wildfire clock")
    args = parser.parse_args()
    print(json.dumps(report(args.trial, args.ticks, args.warmup, args.resume), indent=2))
