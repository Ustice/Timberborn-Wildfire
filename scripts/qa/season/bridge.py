"""Pair the day 80 route trials and identify crossings by the actual water carriers."""
import json
import re
import sys
from pathlib import Path

from recall import PINE, Reading, audit, digest, require


def carriers(log):
    # A sampled crossing must belong to the same trip, including for a repeat volunteer.
    active = {}
    for line in log.splitlines():
        row = re.match(r"^(DUTY|DECK) tick=(\d+) actor=(\w+) phase=(\w+) ", line)
        if not row:
            continue
        kind, tick, actor, phase = row.groups()
        age = int(tick) - PINE.hit
        if kind == "DECK":
            if phase in ("FetchingWater", "ApproachingFire"):
                require(actor in active, "Crossing outside a trip")
                x, y, z = map(float, line.split("at=")[1].split(","))
                require(29 <= x < 32 and 27 <= y < 28 and z == 5, "Off the span")
                active[actor].append(age)
        elif phase == "FetchingWater":
            active[actor] = []
        elif phase == "Idle":
            active.pop(actor, None)
        elif re.search(r" applied=\d", line):
            yield age, active[actor]


def deliveries(folder, result, when):
    trips = list(carriers((folder/"game.log").read_text()))
    require([t for t, _ in trips] == [t for t, _ in result.pours], "Unmatched deliveries")
    print("Delivery steps and deck observations", trips)
    if (folder/"hill-bridge").exists():
        for alarm in (0, when):
            require(next(crossings for age, crossings in trips if age >= alarm), "First carrier missed bridge")
    return trips


def compare(road, bridge):
    require(not (road/"hill-bridge").exists() and (bridge/"hill-bridge").read_text() == "1", "Wrong order")
    for relative in ("probe/ComputeShaders/wildfire_compute_mac", "probe/Scripts/Wildfire.Timberborn.dll",
                     "probe/Scripts/Wildfire.Core.dll"):
        require(digest(road/relative) == digest(bridge/relative), "Different " + relative)
    rows = []
    for folder in (road, bridge):
        require((folder/"repeat-bell").read_text() == "2" and
                (folder/"bell-space").exists() == (road/"bell-space").exists(), "Different interventions")
        copy = digest(folder/"copy"/(folder.name+".timber"))
        first = Reading(folder/"fire-16320.timber")
        result, when, _ = audit(folder)
        identity = (copy, first.cells, first.air, first.tick, first.time, first.phase, result.setup)
        if not rows:
            baseline = identity
        require(identity == baseline, "Different source, opening state or staffing")
        trips = deliveries(folder, result, when)
        rows.append(dict(second=when, flames=list(result.flames.values()), pours=[a for a, _ in trips],
                         lost=len(result.deaths)))
    print(json.dumps(rows, separators=(",", ":")))


if __name__ == "__main__":
    if len(sys.argv) == 2:
        folder = Path(sys.argv[1])
        require((folder/"hill-bridge").read_text() == "1", "No bridge")
        result, when, _ = audit(folder)
        deliveries(folder, result, when)
    else:
        compare(*map(Path, sys.argv[1:]))
