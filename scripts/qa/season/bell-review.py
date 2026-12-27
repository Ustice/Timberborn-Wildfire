"""Verify a real keeper, voluntary participation and a stale burn confirmation."""
import csv
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, check_player, digest, observed_steps, require
from cooling import check_elapsed

ROOT = 39 + 50 * (8 + 50 * 4)


def check_tanks(entities, station, storage, *, backup=False):
    tanks = [e["Components"] for e in entities if e["Template"] == "SmallTank.Folktails"]
    amounts = []
    destinations = []
    for tank in tanks:
        good, = tank["Inventory:Stockpile"]["Storage"]["Goods"]
        require(good["Good"] == "Water", "Unexpected contents")
        amounts.append(good["Amount"])
        if tank.get("SingleGoodAllower", {}).get("AllowedGood") == "Water":
            destinations.append(good["Amount"])
    returned = station["Components"].get("Inventory:Wildfire.BucketReturns", {}).get("Storage", {}).get("Goods", [])
    require(returned == ([] if storage == "opening" else [{"Good": "Water", "Amount": 3}]), "Wrong bell stock")
    require(sorted(amounts) == [23 if storage == "opening" else 20, 28, 30, 30], "Review moved water")
    expected = {"opening": [23, 28, 30, 30], "full": [30]}.get(storage, [])
    require(sorted(destinations) == expected, "Wrong water filters")
    require(station["Components"]["Wildfire.FireBell"]["AllowTankWater"] == (storage == "backup" or backup),
            "Unexpected permission to draw drinking water")


def inspect(save, donor, pending, storage=None, *, paused=False, backup=False):
    with zipfile.ZipFile(save.path) as archive:
        world = json.loads(archive.read("world.json"))
    entities = world["Entities"]
    station, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    worker, = [e for e in entities if e["Components"].get("Worker", {}).get("Workplace") == station["Id"]]
    require(worker["Components"]["BehaviorManager"]["RunningBehavior"] ==
            station["Id"]+":WaitInsideIdlyWorkplaceBehavior", "Keeper left the bell")
    allowed = [e["Template"] for e in entities if
               e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers")]
    require(allowed == ([donor] if donor else []), "Incorrect district permissions")
    if donor:
        job, = [e for e in entities if e["Template"] == donor and
                e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers")]
        assigned = [e["Template"] for e in entities if e["Components"].get("Worker", {}).get("Workplace") == job["Id"]]
        require(job["Components"].get("PausableBuilding", {}).get("Paused", False) == paused, "Wrong pause state")
        staffed = donor in ("WaterPump.Folktails", "LumberjackFlag.Folktails") and not paused
        require(assigned == (["BeaverAdult"] if staffed else []), "Unexpected brigade staffing")
    if storage:
        check_tanks(entities, station, storage, backup=backup)
    order = world["Singletons"].get("WildfirePlannedBurn", {}).get("Sites", "")
    if pending:
        birch, = [e for e in entities if e["Template"] == "Birch" and
                  e["Components"]["BlockObject"]["Coordinates"] == dict(X=39, Y=8, Z=4)]
        require(order.startswith(birch["Id"].replace("-", "")+f"/{ROOT}/") and "," not in order,
                "Expected one order for the reviewed birch")
    else:
        require(not order, "Unexpected pending order")
    return station["Id"], worker["Id"]


def audit(folder, source):
    check_archive(folder)
    if (folder/"player-package.json").exists():
        check_player(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    with (folder/"probe"/"Localizations"/"enUS.csv").open() as file:
        loc = {r[0]: r[1] for r in csv.reader(file) if len(r) >= 2}
    rows = re.findall(r"^BELL_REVIEW volunteers=(\w+) review=(.*)$", log, re.M)
    mode = (folder/"bell-review").read_text()
    require(mode in ("consent", "storage", "staff", "water"), "Unknown review mode")
    distance = mode == "water" and "Wildfire.Burn.DistantCrew" in loc
    if distance:
        require(re.findall(r"^BELL_DEPARTURE (\w+) ", log, re.M) == ["distant", "supplied"],
                "Missing volunteer departure checks")
        for index, (_, review) in enumerate(rows):
            require((loc["Wildfire.Burn.DistantCrew"].format(1, 16) in review) == (index == 0),
                    "Wrong volunteer range warning")
        require(len(rows) == 4, "Missing distance or water review")
        flag, far = rows.pop(0)
        require(flag == "True" and loc["Wildfire.Burn.NoCrew"].format(1) not in far, "Distant worker counted as missing")
    storage = mode == "storage"
    staff = mode == "staff"
    water = mode == "water"
    # Archived storage runs used the empty forester before the staffing check.
    staffing = "Wildfire.Burn.NoCrew" in loc
    require(not staff or staffing, "Missing staffing warning in player package")
    expected = {"water": ["True"]*3, "storage": ["True"]*5, "staff": ["True"]*3, "consent": ["False", "True", "False"]}[mode]
    require([flag for flag, _ in rows] == expected, "Missing consent change")
    for i, (flag, review) in enumerate(rows):
        no_crew = (staff and i != 1) or (mode == "consent" and i == 1)
        if staffing:
            require((loc["Wildfire.Burn.NoCrew"].format(1) in review) == no_crew, "Wrong staffing warning")
        if water:
            require((loc["Wildfire.Burn.NoPickup"].format(1) in review) == (i == 1),
                    "Tank permission did not change the water warning")
            require(loc["Wildfire.Burn.NoBucketStorage"].format(1) not in review, "Missed the empty bell")
        if storage:
            require((loc["Wildfire.Burn.NoBucketStorage"].format(1) in review) == (i in (1, 4)),
                    "Incorrect bucket storage warning")
        require(loc["Wildfire.Burn.Sites"].format(1, 0) in review and
                loc["Wildfire.Burn.Unstaffed"].format(1) not in review and
                (loc["Wildfire.Burn.NoBrigade"].format(1) in review) == (flag == "False"),
                "Wrong brigade warning")
    opened = Reading(folder/"opening.timber")
    require(opened.tick == 16320 and opened.cells[ROOT] == 0x1102, "Unexpected opening")
    crew = inspect(opened, None, False, "opening" if water or storage or mode == "consent" else None)
    phases = {"water": ("supplied", "dry", "restored", "queued"),
              "storage": ("closed", "backup", "full", "queued"),
              "staff": ("empty", "staffed", "paused", "queued"),
              "consent": ("allowed", "withdrawn", "queued")}[mode]
    if distance:
        phases = ("distant", *phases)
    final_donor = None
    if storage or staff or water:
        final_donor = "WaterPump.Folktails" if staffing else "Forester.Folktails"
    for name in phases:
        saved = Reading(folder/(name+".timber"))
        donor = "Forester.Folktails" if name in ("empty", "allowed") else final_donor
        if name == "distant":
            donor = "LumberjackFlag.Folktails"
        stock = "opening" if water else name if storage else None
        require(inspect(saved, donor, name == "queued", stock, backup=water and name != "dry",
                        paused=staff and name in ("paused", "queued")) == crew, "Keeper changed")
        require((saved.tick, saved.time, saved.phase, saved.cells, saved.air) ==
                (opened.tick, opened.time, opened.phase, opened.cells, opened.air), "Field or clock changed")
    end = Reading(folder/"after-fire.timber")
    check_elapsed(opened, end, observed_steps(folder, log))
    require(end.tick == opened.tick+1 and end.cells[ROOT] >> 13 and
            inspect(end, final_donor, False, paused=staff) == crew, "Expected the re-confirmed birch to catch")
    notices = [line for line in log.splitlines() if line.startswith("BELL_ALERT ")]
    warning = {"water": "Wildfire.FireAlert.Keeper", "storage": "Wildfire.FireAlert.NoBucketStorage", "staff": "Wildfire.FireBell.NoCrew",
               "consent": "Wildfire.FireBell.NoParticipation"}[mode]
    restored = re.findall(r"^wildfire_restored_fire_alert tick=(\d+) cell=(\d+)$", log, re.M)
    require(len(restored) == 1 and int(restored[0][0]) == opened.tick and
            opened.cells[int(restored[0][1])] >> 13, "Missing alert for the original flame")
    require(notices == [f"BELL_ALERT tick={end.tick} focus={ROOT} sent=False suppressed=True warning={loc[warning]}"],
            "Wrong fire warning")
    print(mode.capitalize(), "changed. Stale order rejected. New order lit the birch.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
