"""Pair the day 80 route trials and identify crossings by the actual water carriers."""
import json
import re
import sys
from pathlib import Path

from district import compare_spread, district
from incident import checkpoints, trip_timing
from recall import PINE, Reading, audit, check_jobs, digest, history, require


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
    if (folder/"hill-bridge").exists() and when is not None:
        for alarm in (0, when):
            require(next(crossings for age, crossings in trips if age >= alarm), "First carrier missed bridge")
    return trips


def deck_air(folder, log):
    rows = re.findall(r"^HILL_AIR (\d+) (.+)$", log, re.M)
    require([int(t) - PINE.hit for t, _ in rows] == list(range(144)), "Missing deck sample")
    indices = [x + 50*27 + 2500*z for x in range(28, 34) for z in (5, 6)]
    samples = {int(t): [tuple(map(int, pair.split("/"))) for pair in data.split()] for t, data in rows}
    for name in checkpoints(folder)[:-1]:
        state = Reading(folder/name)
        require(samples[state.tick] == [(state.cells[i], state.air[i]) for i in indices], "Deck trace differs from save")
    for zone, cells in (("span", range(2, 8)), ("access", (0, 1, 8, 9, 10, 11))):
        heat, smoke, taint = [], [], []
        for tick, pairs in samples.items():
            require(len(pairs) == len(indices), "Incomplete sample")
            values = [pairs[i] for i in cells]
            if any(c >> 13 or (c >> 4 & 15) >= 2 for c, _ in values):
                heat.append(tick - PINE.hit)
            if any((v >> 3 & 7) >= 3 for _, v in values):
                smoke.append(tick - PINE.hit)
            if any((v >> 3 & 7) and (v >> 6 & 7) for _, v in values):
                taint.append(tick - PINE.hit)
        print(zone, "unsafe steps from heat", heat, "dense smoke", smoke, "tainted smoke", taint)


def single_alarm(folder):
    require((folder/"pond").read_text() == "path" and (folder/"hold-wind").exists() and
            trip_timing(folder) == 3 and not (folder/"bell-space").exists(), "Unexpected district setup")
    log = (folder/"game.log").read_text().split("SEASON finished day=81")[0]
    require(not re.search(r"^(GROVE tick=|BELL_SPACE )", log, re.M), "Unexpected intervention")
    result = district(folder, "volunteers")
    require(list(result.flames) == list(range(144)), "Incomplete flame count")
    check_jobs(folder, history(log), None)
    deck_air(folder, log)
    return result


def route_trial(folder):
    require(not (folder/"bell-haze").exists(), "Controlled smoke belongs in the bell access trial")
    if (folder/"repeat-bell").exists():
        result, when, _ = audit(folder)
        return result, when
    return single_alarm(folder), None


def compare(road, bridge):
    require(not (road/"hill-bridge").exists() and (bridge/"hill-bridge").read_text() == "1", "Wrong order")
    for relative in ("probe/ComputeShaders/wildfire_compute_mac", "probe/Scripts/Wildfire.Timberborn.dll",
                     "probe/Scripts/Wildfire.Core.dll"):
        require(digest(road/relative) == digest(bridge/relative), "Different " + relative)
    rows = []
    repeated = (road/"repeat-bell").exists()
    for folder in (road, bridge):
        require((folder/"repeat-bell").exists() == repeated, "Different trial types")
        if repeated:
            require((folder/"repeat-bell").read_text() == "2" and
                    (folder/"bell-space").exists() == (road/"bell-space").exists(), "Different interventions")
        copy = digest(folder/"copy"/(folder.name+".timber"))
        first = Reading(folder/"fire-16320.timber")
        result, when = route_trial(folder)
        identity = (copy, first.cells, first.air, first.tick, first.time, first.phase, result.setup)
        if not rows:
            baseline = identity
            original = result
        require(identity == baseline, "Different source, opening state or staffing")
        trips = deliveries(folder, result, when)
        rows.append(dict(second=when, flames=list(result.flames.values()), pours=[a for a, _ in trips],
                         lost=len(result.deaths)))
    compare_spread(road, bridge, original, result)
    print("Lost on road and alive with bridge", len(original.deaths & result.alive),
          "lost with bridge and alive on road", len(result.deaths & original.alive))
    print(json.dumps(rows, separators=(",", ":")))


if __name__ == "__main__":
    if len(sys.argv) == 2:
        folder = Path(sys.argv[1])
        require((folder/"hill-bridge").read_text() == "1", "No bridge")
        result, when = route_trial(folder)
        deliveries(folder, result, when)
    else:
        compare(*map(Path, sys.argv[1:]))
