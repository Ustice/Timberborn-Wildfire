"""Check player-directed spark searches in the paused midgame colony."""
import csv
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, check_player, digest, require


def snapshot(path):
    with zipfile.ZipFile(path) as archive:
        world = json.loads(archive.read("world.json"))
    state = {k: v for k, v in world["Singletons"].items() if k.startswith("Wildfire") or k == "DayNightCycle"}
    entities = {e["Id"]: e for e in world["Entities"]}
    # Withdrawing and returning the batch can reorder the bakery's goods.
    for e in entities.values():
        if e["Template"] == "Bakery.Folktails":
            goods = e["Components"]["Inventory:Manufactory"]["Storage"]["Goods"]
            goods.sort(key=lambda item: item["Good"])
    return state, entities


def audit(folder, source):
    check_archive(folder)
    check_player(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    require("wildfire_natural_ignition_" not in log, "Searching triggered a roll")
    opening = Reading(folder/"opening.timber", 128)
    require(opening.day == 452 and sum(opening.beavers) == 100, "Expected the midgame copy")
    state, entities = snapshot(opening.path)
    require((state, entities) == snapshot(folder/"after-search.timber"), "Search changed simulation, clock or entities")

    with (folder/"probe"/"Localizations"/"enUS.csv").open() as file:
        words = {row[0]: row[1] for row in csv.reader(file) if len(row) >= 2}
    targets = [
        ("first", "Birch", (104, 59, 8)),
        ("next", "Pine", (115, 124, 16)),
        ("idle", "Pine", (115, 124, 16)),  # Full output. Keep the existing selection.
        ("cut", "Birch", (95, 10, 1)),
        ("restored", "Birch", (110, 79, 9)),
        ("bakery", "Bakery.Folktails", (49, 42, 5)),
    ]
    expected = []
    for tag, template, (x, y, z) in targets:
        level = 1 if tag == "cut" else 33
        cell = opening.cells[x + 128*(y + 128*z)]
        require(z <= level and cell & 15 and not cell & 0xecf0, f"{tag} needs visible, dry, cold fuel")
        matches = [e["Components"] for e in entities.values() if e["Template"] == template and
                   e["Components"]["BlockObject"]["Coordinates"] == dict(X=x, Y=y, Z=z)]
        require(len(matches) == 1, f"Missing or ambiguous target at {tag}")
        if tag != "bakery":
            require(matches[0]["LivingNaturalResource"]["IsDead"], "Selected live growth")
        hint = words["Wildfire.Spark.Workshop" if tag == "bakery" else "Wildfire.Spark.Dead"]
        status = words["Wildfire.Find.NoWorkshop"] if tag == "idle" else ""
        if tag == "bakery":
            expected.append("SPARK_OUTPUT Bread stock=184 ready=True")
        expected.append(f"FINDER {tag} top={level} target={template} {(x, y, z)} status={status} hint={hint}")
    expected.append("SPARK_OUTPUT Bread stock=189 ready=False")
    rows = [line for line in log.splitlines() if line.startswith(("FINDER ", "SPARK_OUTPUT "))]
    require(rows == expected, f"Unexpected spark search or workshop readiness: {rows}")
    require(re.findall(r"^SEARCH_CANCEL (.+)$", log, re.M) == ["selection", "cutaway", "tab", "close"],
            "Missing cancellation check")
    print(f"Six paused searches passed. Clock, Wildfire state and all {len(entities)} entities preserved.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
