"""Translate native ticks to fire steps and summarize the recorded frame intervals."""
import base64
import json
import math
import re
import statistics
import struct
import zipfile
from dataclasses import dataclass

from recording import checked_source, require

DAWN, SHIFT, END = 417, 512, 1185


@dataclass(frozen=True)
class FireClock:
    # Count steps relative to the start of this recording. Saved step numbers
    # only enter when matching the log. One phase unit is 0.2 game seconds.
    saved_step: int = 0
    phase: int = 0

    def steps(self, tick, period=5):
        return (tick * 3 + self.phase) // period

    def due_tick(self, step, period=5):
        return (step * period - self.phase + 2) // 3


def recorded_clock(folder):
    """Use the same dispatch opportunities for a player and its recorder-only control."""
    require(not (folder / "paired-ticks").exists(), "Expected the standard fire cadence")
    seal = folder / "local-source"
    local = seal.read_text() if seal.exists() else None
    if local is None and not (folder / "copy").exists() and not (folder / "baseline").exists():
        return FireClock()  # Bare timing tables carry no settlement metadata.
    path = checked_source(folder, local)
    return _opening_clock(path) or FireClock()


def saved_clock(path):
    """Resumed comparisons require a Wildfire snapshot even at phase zero."""
    fire = _opening_clock(path)
    require(fire is not None, "Expected a saved owned simulation")
    return fire


def _opening_clock(path):
    with zipfile.ZipFile(path) as archive:
        singletons = json.loads(archive.read("world.json"))["Singletons"]
    require(isinstance(singletons, dict), "Invalid settlement data")
    if "WildfireRuntime" not in singletons:
        return None
    runtime = singletons["WildfireRuntime"]
    require(isinstance(runtime, dict) and isinstance(runtime.get("Snapshot"), str), "Expected a saved owned simulation")
    phase = runtime.get("FirePhaseTicks")
    require(type(phase) is int and 0 <= phase < 10_000_000, "Invalid saved phase")
    header = re.match(r"WF\t2\r?\nOWNED\t([a-zA-Z0-9/+]{32})", runtime["Snapshot"])
    require(header, "Expected a saved owned simulation")
    envelope, version, _, _, _, step = struct.unpack("<6I", base64.b64decode(header[1], validate=True))
    require((envelope, version) == (4, 1), "Unknown saved clock format")
    # Native ticks add three whole units. A sub-unit remainder can never
    # move a dispatch across a tick boundary at the standard cadence.
    return FireClock(step, phase // 2_000_000)


@dataclass(frozen=True)
class Interval:
    ms: float
    first: int
    last: int
    collections: int
    period: int = 5  # native ticks per three fire steps
    fire: FireClock = FireClock()

    @property
    def ticks(self):
        return self.last - self.first

    @property
    def step(self):
        return self.fire.steps(self.last, self.period)

    @property
    def opportunities(self):
        return self.step - self.fire.steps(self.first, self.period)


def intervals(trace, end=END, period=5, *, local=False, fire=FireClock()):
    require(period in (5, 6), "Unknown fire cadence")
    header, *lines = trace.splitlines()
    label, rate = header.split("\t")
    frequency = int(rate)
    require(label == "frequency" and frequency > 0 and len(lines) > 1, "Empty or invalid trace")
    frames = [tuple(map(int, line.split("\t"))) for line in lines]
    require(frames[0][2:4] == (0, 0) and frames[-2][2] < end <= frames[-1][2], "Misaligned endpoints")
    result = []
    for frame, stamp, tick, clock, work, gc in frames:
        require(work in (0, 1) and abs(clock - tick) <= 1, "Clock and settled tick disagree")
        if not local:
            require(work == int((clock + 351) % 768 < SHIFT), "Unexpected native work schedule")
    for previous, current in zip(frames, frames[1:]):
        count, stamp, tick, clock, _, gc = current
        require(count == previous[0] + 1 and stamp > previous[1] and tick >= previous[2]
                and clock >= previous[3] and gc >= previous[5], "Frame or tick discontinuity")
        result.append(Interval((stamp - previous[1]) * 1000 / frequency, previous[2], tick, gc - previous[5], period, fire))
    return result


def collection_gaps(rows):
    # Use the complete callback trace. Collections can fall between ticks,
    # and the last callback has no complete Unity window.
    return [dict(interval=i, fromTick=r.first, toTick=r.last, scheduledSteps=r.opportunities,
                 gapMs=round(r.ms, 3), collections=r.collections)
            for i, r in enumerate(rows, 1) if r.collections]


def summarize(rows):
    require(rows, "Missing interval group")
    values = sorted(r.ms for r in rows)
    n = len(values)
    def percentile(p):
        return round(values[math.ceil(p * n) - 1], 2)
    return dict(n=n, ticks=sum(r.ticks for r in rows), seconds=round(sum(values)/1000, 3),
                median=round(statistics.median(values), 2), mean=round(statistics.mean(values), 2),
                p95=percentile(.95), p99=percentile(.99), peak=round(values[-1], 2),
                over50=sum(ms >= 50 for ms in values), over100=sum(ms >= 100 for ms in values),
                over200=sum(ms >= 200 for ms in values), gc=sum(r.collections for r in rows),
                slowGc=sum(r.ms >= 100 and r.collections > 0 for r in rows),
                over200Gc=sum(r.ms >= 200 and r.collections > 0 for r in rows),
                excess100=round(sum(max(0, ms - 100) for ms in values), 1),
                excess=round(sum(max(0, ms - 50) for ms in values), 1))


def full_window(rows):
    # Only a complete recording or speed segment includes every intervening frame.
    result = summarize(rows)
    result["nativeTicksPerSecond"] = round(1000 * result["ticks"] / math.fsum(r.ms for r in rows), 3)
    return result
