"""Compare dawn outcomes from bell-backup.ts <basin> off and on. Keep the basin fixed."""
from pathlib import Path
import sys

from bell_backup import verify
from check import Reading, check_player, require
from district import duties, tree_outcomes, world
from incident import PINE, checkpoints, timeline, trip_timing, verify_advanced, wind


def enable(data):
    key = b'"Wildfire.FireBell":{"AllowTankWater":false}'
    require(data.count(key) == 1, "Expected one disabled bell")
    return data.replace(key, b'"Wildfire.FireBell":{"AllowTankWater":true}')


def duty_cost(rows, dawn):
    # Observed executor ownership in fire steps. A volunteer may still have
    # a bucket to return after going idle. Count only time actually on duty.
    active = {}
    previous = 0
    steps = periods = 0
    for tick, actor, _, _, owned, *_ in rows:
        now = int(tick)
        require(previous <= now <= dawn and owned in ("True", "False"), "Unexpected duty state")
        previous = now
        if owned == "True" and actor not in active:
            periods += 1
            active[actor] = now
        elif owned == "False" and actor in active:
            steps += now - active.pop(actor)
    return periods, steps + sum(dawn - started for started in active.values())


def outcome(folder, source):
    flow = verify(folder, source)
    require(trip_timing(folder) == 1, "Accelerated trip")
    weather = wind(source)
    require(all(wind(folder/name) == weather for name in ["opening.timber", *checkpoints(folder)]),
            "Wind changed during the trial")
    log = (folder/"game.log").read_text().partition("SEASON finished day=81")[0]
    samples = timeline(log, PINE)
    dawn = Reading(folder/"end.timber").tick
    require(sorted(samples) == list(range(PINE.hit, dawn+1)), "Incomplete fire history")
    before = world(folder/"opening.timber")["Entities"]
    deaths, alive = tree_outcomes(folder, before, world(folder/"end.timber"), log, PINE.hit)
    periods, steps = duty_cost(duties(log), dawn)
    fires = {tick - PINE.hit: s[0] for tick, s in samples.items() if s[0]}
    print("Tank buckets thrown", flow.tank_throws, "returned", flow.tank_returns,
          "still carried", sum(t != "-" for t in flow.carried.values()))
    print("Duty periods", periods, "observed volunteer-steps", steps, "peak flames", max(fires.values()),
          "last fire age", max(fires), "confirmed tree deaths", len(deaths))
    return deaths, alive


def compare(off, on):
    left, right = [(f/"bell-backup").read_text() for f in (off, on)]
    require((left, right) in (("dry-off", "dry-on"), ("wet-off", "wet-on")), "Expected same basin, off then on")
    require(check_player(off) == check_player(on), "Different player builds")
    a, b = (f/"copy"/(f.name + ".timber") for f in (off, on))
    verify_advanced(a, b, enable)
    lost_a, alive_a = outcome(off, a)
    lost_b, alive_b = outcome(on, b)
    print("Fire deaths in both", len(lost_a & lost_b),
          "alive only with backup", len(lost_a & alive_b), "alive only without backup", len(lost_b & alive_a),
          "unmatched deaths", len(lost_a - lost_b - alive_b), len(lost_b - lost_a - alive_a))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
