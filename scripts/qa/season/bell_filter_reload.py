"""Resume the two empty volunteers while every Water filter is still closed."""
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


def audit(folder, source):
    require(check_player(folder) == check_player(source.parent), "Different player package")
    _, opening, _, log = rejoin(folder, source)
    crew = closed(source)
    require(len(crew) == 2 and closed(opening.path) == crew, "Lost the interrupted crew or return plan")
    require(re.findall(r"^BELL_FILTERS tick=(\d+) closed=(\w+)$", log, re.M) == [("16338", "False")],
            "Expected only the scheduled reopening")
    rows = duties(log)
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
