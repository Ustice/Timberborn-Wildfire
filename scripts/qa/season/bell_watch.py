"""Check the selected bell and the normal-speed response window on a district replay."""
import math
import re
from collections import Counter

from delivery import apply_frame
from check import CELLS, burning_fuel
from incident import PINE, require


def clock(log, prepared=False):
    readings = re.findall(r"^BELL_CLOCK age=(\d+) update=(\d+) speed=(\d+)$", log, re.M)
    require(len(readings) == len(re.findall("^BELL_CLOCK ", log, re.M)) == 101, "Incomplete bell clock")
    updates = []
    for step, (age, update, speed) in enumerate(readings):
        require(int(age) == step and int(speed) == (1 if step or prepared else 0), "Unexpected bell watch speed")
        updates.append(int(update))
    # The pine save starts at update 49. Three field steps consume five game updates.
    require(all(update == 49 + (5 * step + 1) // 3 for step, update in enumerate(updates)),
            "Unexpected native updates at default fire cadence")
    return updates


def check_call(log, expected, rows, pours, *, prepared=False):
    updates = clock(log, prepared)
    panels = re.findall(r"^BELL_PANEL age=(\d+) update=(\d+) text=(.*)$", log, re.M)
    require(panels and len(panels) == len(re.findall("^BELL_PANEL ", log, re.M)), "Unreadable bell panel")
    require(all(0 <= int(age) <= 100 and updates[int(age)] <= int(update) <= updates[int(age)] + 1
                for age, update, _ in panels), "Panel outside observed step")
    # Archived kits used the longer workplace caption.
    def participating(message):
        if match := re.search(r"Staffed workplaces (\d+)/(\d+) · ", message):
            return int(match[2]) == expected and int(match[1]) <= expected
        if match := re.search(r"Brigade workplaces · (\d+) opted in · (\d+) staffed /", message):
            return int(match[1]) == expected and int(match[2]) <= expected
        return any(f"{caption} · {expected} /" in message for caption in
                   ("Participating workplaces in district", "Workplaces allowing brigade duty in this district"))

    def fetching(message):
        return "collecting water" in message.lower() or re.search(r"Fetching [1-3] ·|\b[1-3] fetching\b", message)

    if not expected:
        require(any(age == "0" and participating(message) and "Enable fire brigade duty" in message
                    for age, _, message in panels), "Missing consent warning on the selected bell")
        return
    first = next((int(tick) - PINE.hit for tick, _, phase, *_ in rows if phase == "FetchingWater"), None)
    require(first is not None and 0 <= first <= 100, "No early departure")
    require(any(int(age) <= first and participating(message) and "Calling volunteers" in message
                for age, _, message in panels), "Missing participation count or call before departure")
    panel_update = next((int(update) for _, update, message in panels
                         if participating(message) and fetching(message)), None)
    require(panel_update is not None, "Missing pickup status")
    aborts = Counter(reason for step, _, reason, first_turn in loaded_returns(rows)
                     if first_turn and step <= 100)
    print("bell first departure step", first, "updates until panel shows collection", panel_update - updates[0],
          "pours through step 100", [step for step, _ in pours if step <= 100],
          "loaded turnarounds through step 100", dict(aborts))


def loaded_returns(rows):
    # A full tank can temporarily interrupt a return. A resumed deposit
    # has its own position but is still the same unused bucket.
    returning = set()
    for tick, actor, phase, loaded, _, _, _, reason, _ in rows:
        if phase in ("ApproachingFire", "AwaitingApplication"):
            returning.discard(actor)
        if phase == "Returning" and loaded == "True":
            yield int(tick) - PINE.hit, actor, reason, actor not in returning
            returning.add(actor)


def in_reach(position, index):
    # WardenTargetSelector.InReach in save axes. A nearby cell is only
    # a geometric possibility, not proof of a valid approach or a safe pour.
    x, y, z = position
    tx, ty = index % 50, index // 50 % 50
    dx, dy = tx + .5 - x, ty + .5 - y
    dz = index // 2500 - z
    if not all(map(math.isfinite, position)) or dz > 2.25 or dx*dx + dy*dy > 2.25**2:
        return False
    # Downward throws have no height limit beside the worker's floor.
    return dz >= -.25 or tx != int(x) or ty != int(y)


def check_paths(folder, log, entities):
    if "BELL_PATHS" not in log and not (folder/"path-closure.png").exists():
        return  # Historical trials predate this observation.
    paths = [e["Components"]["BlockObject"]["Coordinates"] for e in entities if e["Template"] == "Path"]
    cells = [0] * CELLS
    with (folder/"fire-cells.bin").open("rb") as stream:
        for age in range(38):
            apply_frame(stream, cells, PINE.hit + age)
    words = [cells[p["X"] + 50*p["Y"] + 2500*p["Z"]] for p in paths]
    hot = sum(1 for word in words if word >> 13 or (word >> 4 & 15) >= 5)
    require(paths and re.findall(r"^BELL_PATHS .*$", log, re.M) == [f"BELL_PATHS hot={hot} floating=0"],
            "Path heat warnings disagree with the field or show floating flames")
    print("paths at step 37", len(paths), "unsafe", hot, "burning cells", sum(word >= 8192 for word in words))


def check_returns(folder, log, rows):
    turns = re.findall(r"^TURN_BACK tick=(\d+) actor=([0-9a-f]{32}) safe=(True|False) at=(\S+)$", log, re.M)
    returns = list(loaded_returns(rows))
    expected = [(str(PINE.hit + step), actor) for step, actor, *_ in returns]
    require(len(turns) == len(re.findall("^TURN_BACK ", log, re.M)) and
            [(tick, actor) for tick, actor, *_ in turns] == expected, "Unmatched return position")
    cells = [0] * CELLS
    previous = PINE.hit - 1
    nearby = []
    with (folder/"fire-cells.bin").open("rb") as stream:
        for (tick, _, safe, point), (_, _, _, first_turn) in zip(turns, returns):
            if not first_turn:
                continue
            require(int(tick) >= previous, "Return order")
            while previous < int(tick):
                previous += 1
                apply_frame(stream, cells, previous)
            position = tuple(map(float, point.split(",")))
            count = sum(1 for index, word in enumerate(cells) if burning_fuel(word) and in_reach(position, index))
            nearby.append((int(tick) - PINE.hit, safe == "True", count))
    print("loaded returns (step, safe position, burning fuel within reach)", nearby)
