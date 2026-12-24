"""Resume the empty volunteers while every Water filter is still closed."""
import json
from math import dist
from pathlib import Path
import re
import sys

from bell_backup import closed_crew, pending_bell_return, verify_water
from bell_crew import check_reloaded_crew
from bell_resume import START, rejoin
from check import check_player, require
from district import duties, world
from incident import PINE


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


def check_replacements(rows, crew, bell_bound, checkpoint):
    # The bell can accept a shore return while all tanks refuse water.
    # A runner walking home empty still counts toward the crew limit.
    newcomers = set()
    for stamp, worker, phase, loaded, owned, bound, *_ in rows:
        age = int(stamp) - PINE.hit
        if age >= 18:
            continue
        require(loaded == "False" or worker in bell_bound, "Early bucket without a saved bell return")
        if worker not in crew:
            require(worker not in newcomers and phase == "FetchingWater" and owned == bound == "True",
                    "Unexpected replacement during tank closure")
            newcomers.add(worker)
    if not newcomers:
        return
    bell, = [e["Id"] for e in checkpoint if e["Template"] == "Wildfire.FireBell.Folktails"]
    returning = {e["Id"].replace("-", "") for e in checkpoint if pending_bell_return(
        e["Components"].get("Wildfire.BorrowedDutyExecutor", {}), e["Components"].get("Wildfire.BorrowedReturn", {}), bell)}
    require(newcomers <= returning, "Replacement has no matching shore and bell return plan")


def audit(folder, source):
    # Inspect the exact saved pickup and return plans before admitting any new worker.
    # Keep the compute bundle, assets and all non-code content identical.
    old, new = check_player(source.parent), check_player(folder)
    changed = {name for name in old if old[name] != new.get(name)}
    require(old.keys() == new.keys() and changed <= {"Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll"},
            "Unexpected package change on reload")
    print("Reload changed", sorted(changed))
    _, opening, _, log = rejoin(folder, source)
    crew, bell_bound = closed_crew(world(source)["Entities"])
    require(2 <= len(crew) <= 3 and closed_crew(world(opening.path)["Entities"]) == (crew, bell_bound),
            "Lost the interrupted crew or return plan")
    require(re.findall(r"^BELL_FILTERS tick=(\d+) closed=(\w+)$", log, re.M) == [("16338", "False")],
            "Expected only the scheduled reopening")
    rows = duties(log)
    # Older saves omit the bell on an empty return. Such walkers have no
    # crew slot until their next call. New saves must preserve the binding.
    legacy = {actor for actor, (trip, _) in crew.items() if trip["Phase"] == 3 and "ReturningBell" not in trip}
    if legacy:
        version = json.loads((source.parent/"probe/manifest.json").read_text())["Version"]
        require(tuple(map(int, version.split("."))) < (0, 1, 0, 94), "Empty walker lost the bell")
    check_reloaded_crew(rows, START, crew, unassigned=legacy)
    parent = (source.parent/"game.log").read_text()
    for worker, (trip, _) in crew.items():
        # A volunteer waiting at the pond must reject a closed tank on
        # the next credit boundary and walk home just like the earlier arrival.
        if trip["Phase"] == 3 or (trip["Phase"] == 5 and worker not in bell_bound):
            check_retreat(worker, rows, log, parent)
    check_replacements(rows, crew, bell_bound, world(folder / "fire-16340.timber")["Entities"])
    interrupted = crew.keys() - bell_bound
    require(any(int(r[0]) >= PINE.hit + 18 and r[1] in interrupted and r[2] == "FetchingWater" for r in rows),
            "No interrupted tank-bound worker came back")
    saves = [f"fire-{START+step}.timber" for step in (0, 10, 40, 100, 200, 350)] + ["end.timber"]
    flow = verify_water(folder, source, "resume-filters", saves)
    require(flow.throws and not flow.carried, "No paid throws or missing returns at dawn")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
