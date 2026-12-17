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


def check_tanks(entities, station, storage):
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
    require(station["Components"]["Wildfire.FireBell"]["AllowTankWater"] == (storage == "backup"),
            "Unexpected permission to draw drinking water")


def inspect(save, consent, pending, storage=None):
    with zipfile.ZipFile(save.path) as archive:
        world = json.loads(archive.read("world.json"))
    entities = world["Entities"]
    station, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    worker, = [e for e in entities if e["Components"].get("Worker", {}).get("Workplace") == station["Id"]]
    require(worker["Components"]["BehaviorManager"]["RunningBehavior"] ==
            station["Id"]+":WaitInsideIdlyWorkplaceBehavior", "Keeper left the bell")
    allowed = [e["Template"] for e in entities if
               e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers")]
    require(allowed == (["Forester.Folktails"] if consent else []), "Incorrect district permissions")
    if storage:
        check_tanks(entities, station, storage)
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
    require(mode in ("consent", "storage"), "Unknown review mode")
    storage = mode == "storage"
    expected = ["True"]*5 if storage else ["False", "True", "False"]
    require([flag for flag, _ in rows] == expected, "Missing consent change")
    for i, (flag, review) in enumerate(rows):
        if storage:
            require((loc["Wildfire.Burn.NoBucketStorage"].format(1) in review) == (i in (1, 4)),
                    "Incorrect bucket storage warning")
        require(loc["Wildfire.Burn.Sites"].format(1, 0) in review and
                loc["Wildfire.Burn.Unstaffed"].format(1) not in review and
                (loc["Wildfire.Burn.NoBrigade"].format(1) in review) == (flag == "False"),
                "Wrong brigade warning")
    opened = Reading(folder/"opening.timber")
    require(opened.tick == 16320 and opened.cells[ROOT] == 0x1102, "Unexpected opening")
    crew = inspect(opened, False, False, "opening" if storage else None)
    phases = ("closed", "backup", "full", "queued") if storage else ("allowed", "withdrawn", "queued")
    for name in phases:
        saved = Reading(folder/(name+".timber"))
        require(inspect(saved, storage or name == "allowed", name == "queued", name if storage else None) == crew, "Staff changed")
        require((saved.tick, saved.time, saved.phase, saved.cells, saved.air) ==
                (opened.tick, opened.time, opened.phase, opened.cells, opened.air), "Field or clock changed")
    end = Reading(folder/"after-fire.timber")
    check_elapsed(opened, end, observed_steps(folder, log))
    require(end.tick == opened.tick+1 and end.cells[ROOT] >> 13 and
            inspect(end, storage, False) == crew, "Expected the re-confirmed birch to catch")
    notices = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
               and f" tick={end.tick} " in line and " notification_sent=true " in line]
    warning = "Wildfire.FireAlert.NoBucketStorage" if storage else "Wildfire.FireBell.NoParticipation"
    require(len(notices) == 1 and f" focus_cell_index={ROOT} " in notices[0] and
            f'message="{loc[warning]}"' in notices[0], "Wrong fire warning")
    print("Storage" if storage else "Consent", "changed. Stale order rejected. New order lit the birch.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
