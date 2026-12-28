"""Verify an Iron Teeth water application and restart while the Warden walks back."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, require
from ironfire import OAK
from warden_sprays import trip_ticks, water_targets


def station_state(file):
    with zipfile.ZipFile(file) as archive:
        world = json.loads(archive.read("world.json"))
    tower, = [e for e in world["Entities"] if e["Template"] == "Wildfire.WardenStation.IronTeeth"]
    components = tower["Components"]
    inventory = components.get("Inventory:Wildfire.WardenStation", {})
    goods = inventory.get("Storage", {}).get("Goods", [])
    require(not goods or goods == [{"Good": "Water", "Amount": 1}], "Unexpected station stock")
    workers = {}
    for entity in world["Entities"]:
        c = entity["Components"]
        if "Wildfire.WardenExecutor" in c:
            workers[entity["Id"]] = c["Wildfire.WardenExecutor"]
        require(not c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods"),
                "Worker still carrying a charge")
    return tower["Id"], int(bool(goods)), workers


def parent(folder):
    check_archive(folder)
    require((folder / "district").read_text() == "station", "Expected a completed station trial")
    log = (folder / "game.log").read_text()
    require("SEASON finished day=217" in log and "SEASON failed" not in log, "Incomplete parent")
    require("DISTRICT cleared=9 template=Kohlrabi" in log and "access=(66, 64, 16)" in log, "Different site")
    tower, stored, workers = station_state(folder / "fire-4000.timber")
    require(stored == 1 and not workers, "Station was not ready")
    save = folder / "fire-4010.timber"
    state = Reading(save, 128)
    owner, stored, workers = station_state(save)
    trip, = workers.values()
    require(tower == owner and stored == 0 and trip["Phase"] == 5 and trip["Cell"] == OAK and
            trip["Station"] == tower + ":WardenStation" and state.tick == 4010, "Missing return trip")
    require(not any(word >> 13 for word in state.cells) and state.cells[OAK] >> 10 & 3, "Expected wet oak")
    require(water_targets(log, trip_ticks(folder, log)) == [OAK] and "phase=AwaitingApplication loaded=True" in log,
            "Expected one committed spray")
    require(station_state(folder / "end.timber") == (tower, 1, {}), "Station did not recover")
    return save


def audit(folder, previous):
    source = parent(previous)
    check_archive(folder)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different input")
    require((folder / "district").read_text() == "return" and (folder / "season-clock").read_text() == "3",
            "Incorrect trial")
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    observed, marker, _ = log.partition("SEASON finished day=217")
    require(marker and "wildfire_owned_runtime_initialized origin=saved_world tick=4010 " in observed, "Wrong load")
    opening = folder / "opening.timber"
    require(station_state(opening) == station_state(source), "Warden, route or inventory changed on load")
    initial, reopened, end = (Reading(f, 128) for f in (source, opening, folder / "end.timber"))
    require((initial.time, initial.phase, initial.cells, initial.air, initial.water, initial.beavers) ==
            (reopened.time, reopened.phase, reopened.cells, reopened.air, reopened.water, reopened.beavers),
            "Reload changed physical state")
    require(end.tick == 4103 and end.time == 217*768 and end.phase == 6_000_000, "Wrong dawn")
    steps = [(int(update), int(tick)) for update, tick in re.findall(
        r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", observed, re.M)]
    require(steps == [(5*i - initial.phase//2_000_000, 4010+i) for i in range(1, 94)], "Dispatch gap")
    require("reason=Applied " not in observed and "phase=Returning loaded=False" in observed and
            "staff=1 stock=0 fetching=True" in observed and "staff=1 stock=1 fetching=False" in observed and
            "wildfire_natural_ignition_" not in observed, "Repeated discharge or missing refill")
    require(station_state(folder / "end.timber") == station_state(previous / "end.timber"), "Dawn stock mismatch")
    other = Reading(previous / "end.timber", 128)
    print("At dawn, changed cells", sum(x != y for x,y in zip(end.cells, other.cells)), "transport",
          sum(x != y for x,y in zip(end.air, other.air)), "inventory water", end.water, other.water)


if __name__ == "__main__":
    {"parent": parent, "audit": audit}[sys.argv[1]](*map(Path, sys.argv[2:]))
