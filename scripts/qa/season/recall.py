"""Track individual trips and the native work they return to during two hillside fires."""
import json
import re
import sys
from collections import Counter
from pathlib import Path

from check import Reading, require
from delivery import apply_frame, coordinates
from district import district, world
from incident import PINE, digest, trip_timing, wind

# The fixed-step GPU bucket replay uses the original archived checkpoint.
SECOND = 34 + 50*22 + 2500*4


def second_site(log):
    # Retain the original target for archived comparisons.
    return 35 + 50*20 + 2500*4 if "GROVE_RECALL pine=35,20,4" in log else SECOND


def jobs(save, actors):
    entities = {e["Id"]: e for e in world(save)["Entities"]}
    result = {}
    for key, e in entities.items():
        who = key.replace("-", "")
        if who not in actors:
            continue
        c = e["Components"]
        workplace = c.get("Worker", {}).get("Workplace")
        behavior = c.get("BehaviorManager", {}).get("RunningBehavior", "")
        normal = bool(workplace and behavior.startswith(workplace + ":") and "BorrowedDuty" not in behavior)
        duty = c.get("Wildfire.BorrowedDutyExecutor", {})
        bound = c.get("Wildfire.BorrowedReturn", {}).get("Assigned", False)
        result[who] = (workplace, entities[workplace]["Template"] if workplace else "unemployed",
                       behavior.split(":")[-1], normal, bool(duty or bound))
    return result


def history(log):
    active = set()
    steps = []
    for tick, actor, phase, owned in re.findall(r"^DUTY tick=(\d+) actor=(\w+) phase=(\w+) loaded=\w+ owned=(\w+)", log, re.M):
        age = int(tick) - PINE.hit
        if phase == "FetchingWater":
            require(actor not in active and owned == "True", "Duplicate or unowned trip")
            active.add(actor)
            steps.append((age, actor))
        if phase == "Idle":
            require(owned == "False", "Idle actor still owns the executor")
            active.discard(actor)
        require(len(active) <= 3, "Bell exceeded its crew limit")
    require(steps and not active, "Unfinished crew at dawn")
    return steps


def check_jobs(folder, steps, when):
    actors = {actor for _, actor in steps}
    hired = jobs(folder / "fire-16320.timber", actors)
    require(hired.keys() == actors and all(value[0] for value in hired.values()), "Unexpected hire")
    print("Workplaces", Counter(v[1] for v in hired.values()))
    for tag in ["recall", "fire-16360", "fire-16420", "end"]:
        if tag == "recall" and not when:
            continue
        current = jobs(folder / (tag + ".timber"), actors)
        same = [v for actor, v in current.items() if hired[actor][0] == v[0]]
        resumed = [v[1] for v in same if v[3] and not v[4]]
        print(tag, "same employer", len(same), "with native workplace behavior", resumed,
              "in duty or bound", sum(v[4] for v in current.values()))
        if tag == "end":
            require(not any(v[4] for v in current.values()), "Lingering executor or return assignment")


def audit(folder):
    require((folder / "pond").read_text() == "path" and (folder / "hold-wind").exists() and
            trip_timing(folder) == 3, "Use the paced pond district")
    result = district(folder, "volunteers")
    log = (folder / "game.log").read_text().split("SEASON finished day=81")[0]
    debits = re.findall(r"^BELL_SPACE tick=(\d+) before=(\d+) after=(\d+)", log, re.M)
    if (folder / "bell-space").exists():
        require((folder / "repeat-bell").read_text() == "2" and len(debits) == 1, "Expected one tank debit")
        tick, before, after = map(int, debits[0])
        require(tick == PINE.hit + 40 and 40 <= before <= 120 and before - after == 40, "Unexpected tank debit")
        print("Tank demand at step 40", before, "to", after)
    else:
        require(not debits, "Unexpected tank intervention")
    steps = history(log)
    fire = result.flames
    require(list(fire) == list(range(144)), "Incomplete hillside trace")
    # Replays with the revised panel emit a capture marker. Check every
    # transition in those English-language runs, including the first clear field.
    alerts = re.findall(r"^BELL_RECALL tick=(\d+)", log, re.M)
    if alerts:
        alerts.extend(re.findall(r"^DISTRICT tick=(\d+) .*status=Fire in range\. All ", log, re.M))
    for tick in alerts:
        require(fire[int(tick) - PINE.hit] > 0, "Bell reported a fire after the last flame went out")
    clear = next(t for t in fire if not fire[t])
    repeat = folder / "repeat-bell"
    delay = int(repeat.read_text()) if repeat.exists() else 0
    when = clear + delay if delay else None
    check_jobs(folder, steps, when)
    print("First clear", clear, "trip starts", [t for t, _ in steps])
    plans = re.findall(r"^GROVE tick=(\d+) sites=(\S+) ", log, re.M)
    if not delay:
        require(not plans and not any(fire[t] for t in fire if t >= clear), "Unexpected second fire")
        return
    second = second_site(log)
    require(delay in (2, 40) and plans == [(str(PINE.hit + when - 1), str(second))], "Unexpected planned burn")
    require(not any(fire[t] for t in range(clear, when)), "Earlier fire still active")
    source = Reading(folder / "opening.timber")
    path = folder / "recall.timber"
    save = Reading(path)
    require(save.tick == PINE.hit + when and (save.time - source.time) * 2000000 ==
            when * 10000000 + save.phase - source.phase and wind(path) == wind(folder / "opening.timber"),
            "Clock or wind changed")
    require([i for i, cell in enumerate(save.cells) if cell >> 13] == [second], "Unexpected second ignition")
    hits = [(age, coordinates(point)) for age, point in result.pours if age >= when]
    targets = {i: [] for _, i in hits}
    cells = [0] * len(save.cells)
    with (folder / "fire-cells.bin").open("rb") as trace:
        for age in fire:
            apply_frame(trace, cells, age + PINE.hit)
            for i, readings in targets.items():
                readings.append(cells[i] >> 13)
            if age == when:
                require(tuple(cells) == save.cells, "Second ignition trace mismatch")
            require(sum(v >> 13 > 0 for v in cells) == fire[age], "Missing fire cells")
        require(not trace.read(1), "Unexpected trace tail")
    # A wet cell can stay lit or reignite from its neighbors. These are
    # separate observations, even when two buckets hit the same spot.
    gaps = Counter()
    for age, i in hits:
        levels = targets[i]
        require(levels[age-1], "Second response missed a live target")
        gap = next((t - age for t in range(age, len(levels)) if levels[t]), None)
        gaps[gap] += 1
    print("Pours by horizontal tile", Counter((i % 50, i // 50 % 50) for _, i in hits),
          "steps to next observed flame on exact cell", gaps)
    first = {actor for t, actor in steps if t < when}
    again = {actor for t, actor in steps if t >= when}
    print("Second call", when, "crew", len(again), "repeat workers", len(first & again),
          "peak", max(fire[t] for t in fire if t >= when),
          "clear after", next((t-when for t in fire if t > when and not fire[t]), None),
          "pours", [(t-when, point) for t, point in result.pours if t >= when])

    return result, when, [age for age, _ in steps]


def tank_stock(path):
    tanks = [e["Components"]["Inventory:Stockpile"] for e in world(path)["Entities"]
             if e["Template"] == "SmallTank.Folktails"]
    require(len(tanks) == 4, "Expected four small tanks")
    return sum(g["Amount"] for t in tanks for g in t["Storage"]["Goods"] if g["Good"] == "Water")


def check_watch(folder):
    """Check the selected bell across a full-tank interval and a later alarm."""
    result, when, starts = audit(folder)
    require(when == 60, "Use the late call")
    log = (folder / "game.log").read_text()
    changes = [(int(t) - PINE.hit, message) for t, message in re.findall(
        r"^DISTRICT tick=(\d+) staff=1 keeper=True status=(.+)$", log, re.M)]
    for name in ("fire-16360", "recall"):
        require(tank_stock(folder / (name + ".timber")) == 120, "Not a full-tank replay")
    warning = "On watch. Volunteers need room in a water tank to return unused buckets."
    alarm = "Make room in a reachable tank for unused water."
    quiet = [t for t, message in changes if 20 <= t < when and message == warning]
    require(quiet and not any(result.flames[t] for t in range(quiet[0], when)), "Missing advance warning")
    require(any(t == when and message == alarm for t, message in changes), "Missing emergency message")
    require(not any(t >= when for t in starts), "Unexpected departures during this full-tank call")
    print("Quiet warning at", quiet[0], "fire at", when, "lead", when - quiet[0])


def compare(early, late, spare):
    folders = early, late, spare
    require(len({digest(f/"copy"/(f.name+".timber")) for f in folders}) == 1, "Different starting copies")
    require(len({second_site((f/"game.log").read_text()) for f in folders}) == 1, "Different second pines")
    rows = []
    casualties = []
    for folder, wait, spend in zip(folders, (2, 40, 2), (False, False, True)):
        require((folder/"repeat-bell").read_text() == str(wait) and (folder/"bell-space").exists() == spend,
                "Use early, late and early with spare capacity, in that order")
        result, when, trips = audit(folder)
        casualties.append(result.deaths)
        if not rows:
            setup = result.setup
        require(setup == result.setup, "Different bells, keepers or workplaces")
        rows.append(dict(call=when, flames=list(result.flames.values()), starts=trips,
                         pours=[age for age, _ in result.pours], deaths=len(result.deaths),
                         water=tank_stock(folder/"recall.timber")))
    print("Lost in both early calls", len(casualties[0] & casualties[2]))
    for tag in ["opening", "recall", "fire-16360", "end"]:
        a, b = [Reading(folder/(tag+".timber")) for folder in (early, spare)]
        require(a.tick == b.tick and a.time == b.time and a.phase == b.phase, "Mismatched replay clocks")
        print(tag, "different fire cells", sum(x != y for x, y in zip(a.cells, b.cells)),
              "different air cells", sum(x != y for x, y in zip(a.air, b.air)))
    print(json.dumps(rows, separators=(",", ":")))


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "watch":
        check_watch(Path(sys.argv[2]))
    elif len(sys.argv) == 5 and sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(Path(sys.argv[1]))
