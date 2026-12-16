"""Check pine materials at dawn and after a paused Waterfalls reload."""
import base64
from collections import Counter
import csv
import json
from pathlib import Path
import re
import sys
import zipfile

from check import check_archive, digest, require


def world(path):
    with zipfile.ZipFile(path) as archive:
        return json.loads(archive.read("world.json"))


def pines(data):
    return {e["Id"].replace("-", ""): e["Components"] for e in data["Entities"] if e["Template"] == "Pine"}


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    initial, restored = world(source), world(folder/"restored.timber")
    require(initial["Singletons"]["WildfireRuntime"] == restored["Singletons"]["WildfireRuntime"],
            "Wildfire changed during reload")
    trees = pines(initial)
    require(trees == pines(restored), "Pine state changed")
    check_surfaces(folder, log, initial)


def check_surfaces(folder, log, initial):
    trees = pines(initial)
    stumps = {key for key, values in trees.items()
              if values.get("Yielder:Cuttable", {}).get("Yield") == {"Good": "Log", "Amount": 0}}
    require(len(stumps) == 134 and all(trees[key]["LivingNaturalResource"]["IsDead"] for key in stumps),
            "Expected the exhausted pines")
    damaged = set()
    for line in initial["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines():
        if not line.startswith("BURN\t"):
            continue
        _, encoded, loss, _ = line.split("\t")
        key = base64.b64decode(encoded, validate=True).decode().split(":")[-1].replace("-", "")
        if key in trees and int(loss) > 0:
            damaged.add(key)
    require(stumps < damaged and len(damaged) == 283, "Expected damaged and exhausted trees")
    with (folder/"plant-materials.tsv").open() as stream:
        rows = list(csv.reader(stream, delimiter="\t"))
    copies = {r[3] for r in rows if r[2].endswith(" Wildfire Burned")}
    loaded, = re.findall(r"^PLANT_SURFACES loaded=(\d+) copies=(\d+)$", log, re.M)
    require(int(loaded[1]) == len(copies), "Unaccounted charred materials")
    require(len({r[4] for r in rows}) == 2, "Unexpected number of burned textures")
    require(Counter(r[0] for r in rows) == {key: 11 for key in damaged} and
            Counter(r[0] for r in rows if r[1] == "True") == {key: 1 for key in damaged},
            "Expected eleven slots and one active slot per damaged pine")
    print(len(rows), "charred slots,", len(copies), "copies,", loaded[0], "materials loaded")
    return len(copies)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
