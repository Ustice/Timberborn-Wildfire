"""Compare dawn outcomes after changing tank backup or briefly clearing water filters."""
from dataclasses import dataclass
from pathlib import Path
import sys

from bell_backup import verify
from check import CELLS, Reading, check_player, require
from delivery import apply_frame
from district import duties, tree_outcomes, world
from incident import PINE, checkpoints, timeline, trip_timing, verify_advanced, wind


def enable(data):
    key = b'"Wildfire.FireBell":{"AllowTankWater":false}'
    require(data.count(key) == 1, "Expected one disabled bell")
    return data.replace(key, b'"Wildfire.FireBell":{"AllowTankWater":true}')


@dataclass(frozen=True)
class DutyCost:
    periods: int
    steps: int
    volunteers: int
    peak_outbound: int


def duty_cost(rows, dawn):
    # Observed executor ownership in fire steps. A volunteer may still have
    # a bucket to return after going idle. Count only time actually on duty.
    active = {}
    volunteers, outbound = set(), set()
    previous = peak = 0
    steps = periods = 0
    for tick, actor, phase, _, owned, *_ in rows:
        now = int(tick)
        require(previous <= now <= dawn and owned in ("True", "False"), "Unexpected duty state")
        previous = now
        if owned == "True" and actor not in active:
            periods += 1
            volunteers.add(actor)
            active[actor] = now
        elif owned == "False" and actor in active:
            steps += now - active.pop(actor)
        # A loaded return can resume while the bell dispatches a replacement.
        # It costs labor but does not put another bucket on the way to the fire.
        if actor in active and phase in ("FetchingWater", "AwaitingCredit", "ApproachingFire", "AwaitingApplication"):
            outbound.add(actor)
            peak = max(peak, len(outbound))
        else:
            outbound.discard(actor)
    steps += sum(dawn - started for started in active.values())
    return DutyCost(periods, steps, len(volunteers), peak)


def return_cost(rows):
    # Separate paid deposits from walks that end with the same worker
    # still carrying the bucket. Idle time between retries is free.
    walking = {}
    completed = retries = retry_steps = 0
    for tick, actor, phase, loaded, owned, *_ in rows:
        if phase == "Returning" and loaded == owned == "True":
            walking.setdefault(actor, int(tick))
        elif actor in walking and owned == "False":
            started = walking.pop(actor)
            if loaded == "False":
                completed += 1
            else:
                retries += 1
                retry_steps += int(tick)-started
    return completed, retries, retry_steps, len(walking)


def outcome(folder, source, *, handoffs=()):
    flow = verify(folder, source, handoffs=handoffs)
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
    rows = duties(log)
    cost = duty_cost(rows, dawn)
    deposits, retries, retry_steps, walking = return_cost(rows)
    print("Observed return walks ending empty", deposits, "still loaded", retries,
          "steps on unsuccessful walks", retry_steps, "in progress", walking)
    fires = {tick - PINE.hit: s[0] for tick, s in samples.items() if s[0]}
    # A late crew can shrink the fire after its peak. Count each burning
    # cell once per observation, including a final flicker on spent fuel.
    print("Flaming cell-steps", sum(fires.values()), "smoke level summed over cells and steps",
          sum(frame[2] for frame in samples.values()))
    print("Tank buckets thrown", flow.tank_throws, "returned", flow.tank_returns,
          "still carried", sum(t != "-" for t in flow.carried.values()))
    print("Distinct volunteers", cost.volunteers, "peak fetching or delivering", cost.peak_outbound)
    print("Duty periods", cost.periods, "observed volunteer-steps", cost.steps, "peak flames", max(fires.values()),
          "last fire age", max(fires), "confirmed tree deaths", len(deaths))
    return deaths, alive


def check_first_throw(clear, delayed):
    first = []
    for folder in (clear, delayed):
        rows = duties((folder/"game.log").read_text())
        first.append(min(int(row[0]) for row in rows if row[6] != "-"))
    early = min(first)
    left, right = [0]*CELLS, [0]*CELLS
    with (clear/"fire-cells.bin").open("rb") as a, (delayed/"fire-cells.bin").open("rb") as b:
        for tick in range(PINE.hit, early):
            apply_frame(a, left, tick)
            apply_frame(b, right, tick)
            require(left == right, f"Fire fields diverged before a bucket landed at {tick}")
    print("First throws after", first[0]-PINE.hit, "and", first[1]-PINE.hit, "steps. Same fire field until delivery.")


def compare(off, on):
    left, right = [(f/"bell-backup").read_text() for f in (off, on)]
    filters = (left, right) == ("wet-off", "wet-filters")
    require(filters or (left, right) in (("dry-off", "dry-on"), ("wet-off", "wet-on")),
            "Expected same basin, off then on or wet filters")
    require(check_player(off) == check_player(on), "Different player builds")
    a, b = (f/"copy"/(f.name + ".timber") for f in (off, on))
    verify_advanced(a, b, (lambda data: data) if filters else enable)
    lost_a, alive_a = outcome(off, a)
    lost_b, alive_b = outcome(on, b)
    if filters:
        check_first_throw(off, on)
    print("Fire deaths in both", len(lost_a & lost_b),
          "alive only in", right, len(lost_a & alive_b), "alive only in", left, len(lost_b & alive_a),
          "unmatched deaths", len(lost_a - lost_b - alive_b), len(lost_b - lost_a - alive_a))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
