"""Verify a real keeper, voluntary participation and a stale burn confirmation."""
import csv
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed

ROOT = 39 + 50 * (8 + 50 * 4)


def inspect(save, consent, pending):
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
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    with (folder/"probe"/"Localizations"/"enUS.csv").open() as file:
        loc = {r[0]: r[1] for r in csv.reader(file) if len(r) >= 2}
    rows = re.findall(r"^BELL_REVIEW volunteers=(\w+) review=(.*)$", log, re.M)
    require([flag for flag, _ in rows] == ["False", "True", "False"], "Missing consent change")
    for flag, review in rows:
        require(loc["Wildfire.Burn.Sites"].format(1, 0) in review and
                loc["Wildfire.Burn.Unstaffed"].format(1) not in review and
                (loc["Wildfire.Burn.NoBrigade"].format(1) in review) == (flag == "False"),
                "Wrong brigade warning")
    opened = Reading(folder/"opening.timber")
    require(opened.tick == 16320 and opened.cells[ROOT] == 0x1102, "Unexpected opening")
    crew = inspect(opened, False, False)
    for name in ("allowed", "withdrawn", "queued"):
        saved = Reading(folder/(name+".timber"))
        require(inspect(saved, name == "allowed", name == "queued") == crew, "Staff changed")
        require((saved.tick, saved.time, saved.phase, saved.cells, saved.air) ==
                (opened.tick, opened.time, opened.phase, opened.cells, opened.air), "Field or clock changed")
    end = Reading(folder/"after-fire.timber")
    check_elapsed(opened, end, observed_steps(folder, log))
    require(end.tick == opened.tick+1 and end.cells[ROOT] >> 13 and
            inspect(end, False, False) == crew, "Expected the re-confirmed birch to catch")
    notices = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
               and f" tick={end.tick} " in line and " notification_sent=true " in line]
    require(len(notices) == 1 and f" focus_cell_index={ROOT} " in notices[0] and
            f'message="{loc["Wildfire.FireBell.NoParticipation"]}"' in notices[0], "Wrong fire warning")
    print("Same keeper. No brigade, one workplace, no brigade. Stale order rejected. New order lit the birch.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
