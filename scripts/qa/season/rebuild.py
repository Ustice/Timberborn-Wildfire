"""Compare private saves taken on either side of a single paused full-cost rebuild."""
import base64
import json
import sys
import zipfile
from collections import Counter
from pathlib import Path

from check import Reading, require


def world(file):
    with zipfile.ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = {e["Id"]: e for e in data["Entities"]}
    require(len(entities) == len(data["Entities"]), "Duplicate entity")
    return data["Singletons"]["WildfireRuntime"], entities


def check_order(before, after, log):
    original, current = before
    replacement, changed = after
    removed, added = current.keys() - changed.keys(), changed.keys() - current.keys()
    require(len(removed) == len(added) == 1, "Expected exactly one replacement")
    old, new = next(iter(removed)), next(iter(added))
    require(f"wildfire_owned_player_rebuild original={old} replacement={new} full_cost=True" in log,
            "Missing native replacement receipt")
    require(all(current[k] == changed[k] for k in current.keys() & changed.keys()), "Unrelated mutation or refund")
    require(current[old]["Template"] == changed[new]["Template"], "Template changed")
    prior, site = current[old]["Components"], changed[new]["Components"]
    require(prior["BlockObject"] == site["BlockObject"], "Placement changed")
    require(prior.get("PausableBuilding") == site.get("PausableBuilding"), "Pause preference changed")
    require("ConstructionSite" not in prior and prior.get("BlockObjectState", {}).get("Finished", True),
            "Original already under construction")
    require(not site["BlockObjectState"]["Finished"] and site["ConstructionSite"]["BuildTimeProgressInHours"] == 0,
            "Replacement must start unfinished at zero progress")
    for key, inventory in site.items():
        if key.startswith("Inventory:"):
            require(not inventory.get("Storage", {}).get("Goods"), "Replacement received stock")
    target = base64.b64encode(f"structure:entity:{old}".encode()).decode()
    records = original["Snapshot"].splitlines()[2:]
    hits = [line for line in records if line.startswith(f"BURN\t{target}\t")]
    require(len(hits) == 1 and int(hits[0].split("\t")[2]) > 0, "Missing original structure damage")
    records.remove(hits[0])
    require(Counter(records) == Counter(replacement["Snapshot"].splitlines()[2:]),
            "Expected only the replaced owner's damage record to retire")
    return changed[new]


def check_paused(before, after):
    require((before.tick, before.phase, before.time, before.seed, before.cells, before.air) ==
            (after.tick, after.phase, after.time, after.seed, after.cells, after.air), "Paused field changed")


def audit(before, after, game_log, size):
    site = check_order(world(before), world(after), game_log.read_text())
    check_paused(Reading(before, size), Reading(after, size))
    print(site["Template"], "replacement started empty, other entities and fire fields unchanged")


if __name__ == "__main__":
    if len(sys.argv) != 5:
        sys.exit("Expected before.timber after.timber game.log square-map-width")
    audit(*map(Path, sys.argv[1:4]), int(sys.argv[4]))
