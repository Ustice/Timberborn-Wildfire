"""Compare each policy against the same copied district, starting at ignition."""
from collections import Counter
from pathlib import Path
import sys

from bell_resume import check_trace
from bell_water import audit_water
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
    require(policy in ("on", "off") and digest(source) == SOURCES[basin], "Unexpected crossing fixture")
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


def verify(folder, source):
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different comparison input")
    check_player(folder)
    audit(folder)
    mode = (folder / "bell-backup").read_text()
    require(mode in {"dry-on", "wet-on", "dry-off", "wet-off"}, "Unknown comparison")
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
    hits = Counter(row[1] for row in rows if row[6] != "-")
    require(flow.throws == hits and sum(hits.values()) == len(pours), "Missing paid throws")
    active, fills = set(), Counter()
    for _, worker, _, loaded, *_ in rows:
        if loaded == "True" and worker not in active:
            active.add(worker)
            fills[worker] += 1
        if loaded == "False":
            active.discard(worker)
    require(fills == Counter(worker for worker, _ in flow.pickups) and active == flow.carried.keys(),
            "Bucket stock disagrees with worker history")
    # Several volunteers can land a bucket in the same simulation step.
    receipts = [(PINE.hit + age, coordinates(point)) for age, point in pours]
    states = [Reading(folder / name) for name in checkpoints(folder)]
    check_trace(folder, Reading(folder / "opening.timber"), states[-1], receipts, False, checkpoints=states[:-1])
    print(mode, "tank", sum(t != "-" for _, t in flow.pickups), "shore", sum(t == "-" for _, t in flow.pickups))
    return flow


if __name__ == "__main__":
    if len(sys.argv) == 4:
        prepare(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
    else:
        verify(*map(Path, sys.argv[1:]))
