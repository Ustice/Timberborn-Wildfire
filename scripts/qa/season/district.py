"""Compare a staffed Fire Bell with and without workplace participation."""
import json
import re
import sys
from collections import Counter
from pathlib import Path
from zipfile import ZipFile

from incident import PINE, Reading, audit, checkpoints, digest, require, scenario, trip_timing, wind


def workplaces(file):
    with ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    staff = [e["Id"] for e in entities if e["Components"].get("Worker", {}).get("Workplace") == bell["Id"]]
    flags = {e["Id"]: e["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"]
             for e in entities if e["Id"] != bell["Id"] and "Wildfire.FireBrigadeWorkplace" in e["Components"]}
    require(len(flags) == 13 and len(staff) == 1, "Expected staffed district")
    return bell, staff, flags


def water_trips(rows, final):
    # Match phase transitions rather than counting rendered frames. A loaded
    # return can go idle while waiting for room and then resume the same trip.
    carried = set()
    previous = {}
    pours, returns, fills = [], [], []
    for tick, actor, phase, loaded, owned, bound, point, abort, _ in rows:
        step = int(tick) - PINE.hit
        if loaded == "True":
            require(bound == "True", "Missing return destination")
            if actor not in carried:
                require(phase == "ApproachingFire" and owned == "True", "Unobserved pickup")
                carried.add(actor)
                fills.append(step)
        elif actor in carried:
            require(bound == "False", "Still bound after consuming or depositing")
            if point == "-":
                require(previous[actor] == "Returning", "Lost a bucket without a return")
                returns.append(step)
            else:
                require(previous[actor] == "AwaitingApplication" and phase == "Returning" and
                        owned == "True" and abort == "-", "Invalid application receipt")
                pours.append((step, point))
            carried.remove(actor)
        previous[actor] = phase
    with ZipFile(final) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    saved = set()
    for entity in entities:
        c = entity["Components"]
        goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        if goods:
            require(goods == [{"Good": "Water", "Amount": 1}] and
                    c["Wildfire.BorrowedReturn"]["Assigned"], "Unbound water at dawn")
            saved.add(entity["Id"].replace("-", ""))
    require(carried == saved, "Return cargo disagrees with dawn save")
    print("water", "fills", fills, "applications", pours, "returns", returns, "retained", len(saved))


def district(folder, mode):
    require((folder/"district").read_text() == mode and scenario(folder) == PINE, "Wrong district trial")
    audit(folder)
    log = (folder/"game.log").read_text().split("SEASON finished day=81")[0]
    expected = 13 if mode == "volunteers" else 0
    require(f"DISTRICT mode={mode} workplaces=13 opted={expected}" in log, "Unexpected participation")
    bell, staff, flags = workplaces(folder/PINE.checkpoints[0])
    require(sum(flags.values()) == expected, "Opt-in mismatch")
    rows = re.findall(r"^DUTY tick=(\d+) actor=([0-9a-f]{32}) phase=(\w+) loaded=(\w+) owned=(\w+) "
                      r"bound=(\w+) applied=(\S+) abort=(\S+) escape=(\w+)", log, re.M)
    require(len(rows) == len(re.findall(r"^DUTY ", log, re.M)), "Unreadable duty transition")
    water_trips(rows, folder/"end.timber")
    if not expected:
        require(all(phase == "Idle" and loaded == bound == "False" and point == "-"
                    for _, _, phase, loaded, _, bound, point, _, _ in rows), "Borrowed without permission")
    observed = [(int(t) - PINE.hit, int(n)) for t, n in re.findall(r"^INCIDENT tick=(\d+) flames=(\d+)", log, re.M)]
    print(mode, "peak observed", max(observed, key=lambda sample: sample[1]), "last observed flame",
          max(t for t, n in observed if n), "phases", Counter(row[2] for row in rows))
    return bell, staff, flags.keys()


def compare(control, prepared):
    protected = district(control, "protected")
    volunteers = district(prepared, "volunteers")
    require(protected == volunteers, "Different keeper, stations or workplaces")
    require(digest(control/"copy"/(control.name+".timber")) == digest(prepared/"copy"/(prepared.name+".timber")),
            "Different input saves")
    require(trip_timing(control) == trip_timing(prepared), "Different clocks")
    for name in checkpoints(control):
        a, b = control/name, prepared/name
        left, right = Reading(a), Reading(b)
        match = left.cells == right.cells and left.air == right.air
        if name == PINE.checkpoints[0]:
            require(match and wind(a) == wind(b), "Different starting field or wind")
        print(name, "same field", match, "same wind", wind(a) == wind(b), "burning",
              sum(bool(v >> 13) for v in left.cells), sum(bool(v >> 13) for v in right.cells))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
