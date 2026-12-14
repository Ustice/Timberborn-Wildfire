"""Trace native factory inventory and atmosphere on a pinned settlement copy."""
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, require


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require("FACTORY complete" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|indeterminate operation|^wildfire_\w+_failed ", log, re.M),
        "Incomplete or unsafe watch")
    peak = 0
    for tick in (0, 1, 3, 6, 12, 24, 48):
        file = folder/("opening.timber" if not tick else f"factory-{tick}.timber")
        r = Reading(file, 128)
        require(r.tick == tick, "Missed checkpoint")
        with zipfile.ZipFile(file) as archive:
            world = json.loads(archive.read("world.json"))
        goods = [item["Amount"] for e in world["Entities"] if e["Template"] == "ExplosivesFactory.Folktails"
                 for item in e["Components"]["Inventory:Manufactory"]["Storage"]["Goods"] if item["Good"] == "Explosives"]
        burning = sum(bool(v & 0xe000) for v in r.cells)
        smoke = max(v >> 3 & 7 for v in r.air)
        peak = max(peak, smoke)
        print(tick, goods, "burning", burning, "peak smoke", smoke)
        if not tick:
            require(goods == [5, 5] and not burning and not smoke, "Wrong factory baseline")
        if tick == 48:
            require(not goods and not burning and not smoke, "Factories or field still active")
    require(peak >= 6, "No dense plume observed")
    require("source=stored_explosives " in log, "No blast registered")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
