"""Summarize non-overlapping Wildfire work in the local steady four-pine trial."""
import math
import re
import statistics
import sys
from pathlib import Path

from snapshot import Snapshot, require, steady_clock

PHASES = {
    "timberborn_step": ("prepare", "dispatch", "delivery"),
    "timberborn_followup": ("ash_sync", "ash_effects", "beavers", "completed_events"),
    "owned_runtime": ("capture", "reread", "plan"),
}
MARKER = re.compile(r"^wildfire_(\w+)_profile tick=(\d+) ")


def summarize(folder):
    start, end = (Snapshot(folder / name) for name in ("queued.timber", "after.timber"))
    require((folder / "fixed").exists() and end.tick - start.tick == 120, "Expected 120 steady steps")
    steady_clock(start, end)
    readings = {}
    for line in (folder / "game.log").read_text().splitlines():
        match = MARKER.match(line)
        if not match or match[1] not in PHASES:
            continue
        kind, tick = match[1], int(match[2])
        if tick <= start.tick or tick > end.tick:
            continue
        require((kind, tick) not in readings, f"Duplicate {kind} at {tick}")
        fields = dict(re.findall(r"(\w+)_ms=(\S+)", line))
        values = {field: float(fields[field]) for field in PHASES[kind]}
        require(all(math.isfinite(v) and v >= 0 for v in values.values()), "Invalid elapsed time")
        readings[kind, tick] = values
    totals, inspection, planning = [], [], []
    for tick in range(start.tick + 1, end.tick + 1):
        # Runtime, GPU and closure spans nest inside dispatch. Never add them twice.
        totals.append(sum(readings["timberborn_step", tick].values()) +
                      sum(readings["timberborn_followup", tick].values()))
        runtime = readings["owned_runtime", tick]
        inspection.append(runtime["capture"] + runtime["reread"])
        planning.append(runtime["plan"])
    return dict(median=statistics.median(totals), p95=sorted(totals)[math.ceil(.95*len(totals))-1],
                capture_and_reread=statistics.median(inspection), plan=statistics.median(planning))


if __name__ == "__main__":
    for index, path in enumerate(sys.argv[1:], 1):
        print(index, " ".join(f"{key}={value:.1f}ms" for key, value in summarize(Path(path)).items()))
