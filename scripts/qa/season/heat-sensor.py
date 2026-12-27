"""Check sensor decisions against an independent decode of native terrain and heat."""
import json
from pathlib import Path
import re
import sys
import zipfile

from deck import world
from check import Reading, check_archive, digest, require


def peaks(path, x):
    cells = Reading(path).cells
    with zipfile.ZipFile(path) as file:
        terrain = json.loads(file.read("world.json"))["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    box = [i + 50*j + 2500*k for i in range(x-2, min(50, x+3))
           for j in range(36, 41) for k in range(9, 14)]
    return tuple(max(cells[i] >> 4 & 15 for i in box if include or terrain[i] == "0")
                 for include in (False, True))


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    mode = (folder/"heat-sensor").read_text()
    fresh = mode == "fresh"
    require("HILLSIDE complete" in log, "Missing result")
    if mode != "resume":
        require((folder/"combined.png").is_file(), "Missing sensor with heat view")
        rects = re.search(r"^HILLSIDE legend=\(x:([\d.]+), y:[\d.]+, width:([\d.]+), [^)]*\) selector=\(x:([\d.]+),", log, re.M)
        require(rects is not None, "Missing panel measurements")
        left, width, selector = map(float, rects.groups())
        require(0 < width and left + width < selector, "Heat legend intrudes into the sensor panel")
    for x in [47, 48]:
        require(peaks(source, x) == (7, 14), "Unexpected site")
    if fresh:
        path = folder/"flame.timber"
        _, entities = world(path)
        cells = Reading(path).cells
        for x, y, z, level in [(47, 38, 11, 0), (42, 12, 5, 7)]:
            sensor, = [e["Components"] for e in entities.values() if e["Template"] == "Wildfire.HeatSensor.Folktails"
                       and e["Components"]["BlockObject"]["Coordinates"] == {"X": x, "Y": y, "Z": z}]
            data = sensor["Wildfire.HeatSensor"]
            box = [cells[i + 50*j + 2500*k] for i in range(x-2, x+3)
                   for j in range(y-2, y+3) for k in range(z-2, z+3)]
            require(max((c >> 13 for c in box if c & 15), default=0) == level, "Unexpected local fire")
            require(data["Scope"] == "Flame" and data["Flame"] == level, "Wrong flame reading")
            require(data["Threshold"] == 1 and data["OtherThreshold"] == 10, "Lost threshold")
            require(sensor["Automator"]["State"] == ("On" if level else "Off"), "Wrong fire signal")
    before = Reading(source)
    stages = [("sensors", (fresh, fresh)), ("mixed", (not fresh, fresh)),
              ("copied", (not fresh, not fresh))]
    if mode == "resume":
        stages = [("opening", (True, False)), ("restored", (True, False)), ("advanced", (True, False))]
    for stage, modes in stages:
        path = folder/f"{stage}.timber"
        _, entities = world(path)
        if stage == "advanced":
            require(Reading(path).tick >= before.tick + 18, "Fire did not advance")
        else:
            require(Reading(path).tick == before.tick, "Fire advanced during comparison")
        for x, exposed in zip((47, 48), modes):
            sensor, = [e["Components"] for e in entities.values()
                       if e["Template"] == "Wildfire.HeatSensor.Folktails" and
                       e["Components"]["BlockObject"]["Coordinates"] == {"X": x, "Y": 38, "Z": 11}]
            data = sensor["Wildfire.HeatSensor"]
            require(data["Threshold"] == 10 and data["Mode"] == "GreaterOrEqual", "Comparison changed")
            require(data["Scope"] == ("Exposed" if exposed else "IncludingGround"), "Unexpected scope")
            surface, all_cells = peaks(path, x)
            require(data["Reading"] == all_cells, "Incorrect ground-inclusive peak")
            # An untouched pre-upgrade instrument only has the old cache until its first tick.
            if mode != "legacy" or exposed or "Exposed" in data:
                require(data["Exposed"] == surface, "Incorrect exposed peak")
            reading = data["Exposed"] if exposed else data["Reading"]
            signal = sensor["Automator"]["State"]
            require(signal == ("On" if reading >= 10 else "Off"), "Incorrect saved output")
            print(f"{stage} x={x} {data['Scope']} {reading} {signal}")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
