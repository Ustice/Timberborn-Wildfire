"""Compare each policy against the same copied district, starting at ignition."""
from pathlib import Path
import re
import sys

from bell_resume import check_trace
from bell_water import audit_water, check_buckets
from check import Reading, check_player, digest, require
from delivery import coordinates
from district import duties, water_trips, workplaces, world
from incident import PINE, audit, checkpoints, verify_advanced, write_advanced

SOURCES = {
    "wet": "06f1e85279a2f7148128fa16506e0c91947ab70652c54a92c10e26b2e340483d",
    "dry": "c827c230d1ceeb00f8263a86d54a5c864c69da048623944e92bc80d14c1efeb4",
}


def prepare(mode, source, dest):
    basin, policy = mode.split("-")
    require((policy in ("on", "off") or mode == "wet-filters") and digest(source) == SOURCES[basin], "Unexpected crossing fixture")
    key = b'"Template":"Wildfire.FireBell.Folktails","Components":{'
    value = b'true' if policy == "on" else b'false'

    def toggle(data):
        require(data.count(key) == 1 and b'"AllowTankWater"' not in data, "Expected one legacy Fire Bell")
        return data.replace(key, key + b'"Wildfire.FireBell":{"AllowTankWater":' + value + b'},')

    write_advanced(source, dest, toggle)
    verify_advanced(source, dest, toggle)


def tanks(entities):
    def stock(c):
        goods = c['Inventory:Stockpile'].get('Storage', {}).get('Goods', [])
        return sum(g['Amount'] for g in goods if g['Good'] == 'Water')
    return {e['Id'].replace('-', ''): stock(e['Components']) for e in entities if e['Template'] == 'SmallTank.Folktails'}


def check_filters(rows, working):
    # The first two legs can run before the filter is cleared. Nobody
    # starts a replacement trip or gains a bucket until storage reopens.
    checkpoint = {}
    outbound = set()
    refused = set()
    resumed = False
    for stamp, worker, phase, loaded, owned, _, _, reason, _ in rows:
        age = int(stamp) - PINE.hit
        if age < 18:
            require(loaded == "False", "Bucket filled before storage reopened")
            # A quicker walk can already be turning back at the step 10 save.
            # Require the saved phase to match that worker's latest transition.
            if age <= 10:
                checkpoint[worker] = {"Returning": 3, "FetchingWater": 4, "AwaitingCredit": 5}.get(phase)
            if phase == "FetchingWater":
                require(age <= 5 and owned == "True", "New trip with no destination")
                outbound.add(worker)
            if phase == "Returning" and reason == "return_unavailable":
                require(5 <= age and worker in outbound, "Unrelated empty return")
                refused.add(worker)
        elif phase == "FetchingWater" and worker in refused:
            resumed = True
    require(working and set(working) == outbound == refused, "Lost a volunteer at the bank")
    require(working == checkpoint, "Step 10 saved the wrong volunteer phase")
    require(resumed, "No interrupted worker volunteered again")


def verify_filters(folder, log, rows, pours):
    require(re.findall(r"^BELL_FILTERS tick=(\d+) closed=(\w+)$", log, re.M) ==
            [("16325", "True"), ("16338", "False")], "Wrong filter schedule")
    for save, allowed in (("opening", "Water"), ("fire-16330", None), ("fire-16360", "Water")):
        entities = world(folder/(save+".timber"))["Entities"]
        require([e["Components"].get("SingleGoodAllower", {}).get("AllowedGood") for e in entities
                 if e["Template"] == "SmallTank.Folktails"] == [allowed]*4, "Wrong tank filters")
        if allowed is None:
            working = {e["Id"].replace("-", ""): duty["Phase"] for e in entities
                       if (duty := e["Components"].get("Wildfire.BorrowedDutyExecutor", {})).get("WaterSortie")}
            check_filters(rows, working)
    require(pours and pours[0][0] > 18, "Missing paid throw after storage reopened")


def verify(folder, source):
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different comparison input")
    check_player(folder)
    audit(folder)
    mode = (folder / "bell-backup").read_text()
    require(mode in {"dry-on", "wet-on", "dry-off", "wet-off", "wet-filters"}, "Unknown comparison")
    return verify_water(folder, source, mode, checkpoints(folder))


def verify_water(folder, source, mode, saves):
    allow = mode.endswith("-on")
    before = world(folder / "opening.timber")["Entities"]
    end = world(folder / "end.timber")["Entities"]
    log = (folder / "game.log").read_text().partition("SEASON finished day=81")[0]
    require(len(tanks(before)) == 4 and "DISTRICT mode=rejoin workplaces=13 opted=13" in log,
            "Unexpected district setup")
    for entities in (world(source)["Entities"], before, end):
        bell, _, _ = workplaces(entities)
        require(bell["Components"]["Wildfire.FireBell"]["AllowTankWater"] is allow, "Lost water policy")
    flow = audit_water((folder / 'bell-water.txt').read_text().splitlines(), tanks(before), tanks(end), allow_tank=allow)
    rows = duties(log)
    pours = water_trips(rows, end)
    check_buckets(flow, rows, pours)
    if mode == "wet-filters":
        verify_filters(folder, log, rows, pours)
    # Several volunteers can land a bucket in the same simulation step.
    receipts = [(PINE.hit + age, coordinates(point)) for age, point in pours]
    states = [Reading(folder / name) for name in saves]
    check_trace(folder, Reading(folder / "opening.timber"), states[-1], receipts, False, checkpoints=states[:-1])
    print(mode, "tank", sum(t != "-" for _, t in flow.pickups), "shore", sum(t == "-" for _, t in flow.pickups))
    return flow


if __name__ == "__main__":
    if len(sys.argv) == 4:
        prepare(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
    else:
        verify(*map(Path, sys.argv[1:]))
