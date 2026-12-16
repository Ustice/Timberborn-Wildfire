"""Resume the two empty volunteers while every Water filter is still closed."""
from math import dist
from pathlib import Path
import re
import sys

from bell_backup import verify_water
from bell_resume import START, rejoin
from check import check_player, require
from district import duties, world
from incident import PINE


def closed(file):
    entities = world(file)["Entities"]
    filters = [e["Components"].get("SingleGoodAllower", {}).get("AllowedGood")
               for e in entities if e["Template"] == "SmallTank.Folktails"]
    require(filters == [None]*4, "Water filter reopened on load")
    crew = {}
    for entity in entities:
        components = entity["Components"]
        trip = components.get("Wildfire.BorrowedDutyExecutor", {})
        if trip.get("WaterSortie"):
            require(trip["Phase"] in (3, 4, 5), "Unexpected loaded trip")
            crew[entity["Id"].replace("-", "")] = (trip, components["Wildfire.BorrowedReturn"])
    return crew


def check_retreat(worker, rows, log, parent):
    # The pond is several steps from work on this crossing. The first owned
    # tick should drop the stale tank binding and keep the return walk.
    # If already unbound at save time the observer sees no new transition.
    first = next((r for r in reversed(rows) if r[1] == worker and int(r[0]) <= START+1), None)
    require(first and first[2:6] == ("Returning", "False", "True", "False"), "Dropped the empty return on load")
    stop = re.search(rf"^STOOD_DOWN tick=(\d+) actor={worker} at=(\S+)$", log, re.M)
    require(stop and START < int(stop[1]) < PINE.hit + 18, "Interrupted walk home")
    # The saved Origin is the entrance. By the time duty ends, the worker
    # is back inside. Compare actual transforms at departure and return.
    start = re.search(rf"^INTAKE tick=\d+ actor={worker} phase=FetchingWater source=\S+ at=(\S+)", parent, re.M)
    require(start, "Missing departure position")
    x, z, y = map(float, start[1].split(","))
    distance = dist((x, y, z), map(float, stop[2].split(",")))
    print("Empty return ended at step", int(stop[1])-PINE.hit, "distance from departure", distance)
    require(distance < .01, "Did not return to the original workplace")


def audit(folder, source):
    # Exercise a save made before the empty return binding was released.
    # Keep the compute bundle, assets and all non-code content identical.
    old, new = check_player(source.parent), check_player(folder)
    changed = {name for name in old if old[name] != new.get(name)}
    require(old.keys() == new.keys() and changed <= {"Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll"},
            "Unexpected package change on reload")
    print("Reload changed", sorted(changed))
    _, opening, _, log = rejoin(folder, source)
    crew = closed(source)
    require(len(crew) == 2 and closed(opening.path) == crew, "Lost the interrupted crew or return plan")
    require(re.findall(r"^BELL_FILTERS tick=(\d+) closed=(\w+)$", log, re.M) == [("16338", "False")],
            "Expected only the scheduled reopening")
    rows = duties(log)
    for worker, (trip, _) in crew.items():
        if trip["Phase"] == 3:
            check_retreat(worker, rows, log, (source.parent/"game.log").read_text())
    for stamp, worker, phase, loaded, *_ in rows:
        if int(stamp) < PINE.hit + 18:
            require(worker in crew and loaded == "False", "New worker or early bucket")
    require(any(int(r[0]) >= PINE.hit + 18 and r[1] in crew and r[2] == "FetchingWater" for r in rows),
            "Neither interrupted worker came back")
    saves = [f"fire-{START+step}.timber" for step in (0, 10, 40, 100, 200, 350)] + ["end.timber"]
    flow = verify_water(folder, source, "resume-filters", saves)
    require(flow.throws and not flow.carried, "No paid throws or missing returns at dawn")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
