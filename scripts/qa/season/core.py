"""Place one native map object on the same hillside as the construction trial."""
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, require, SOURCE


def prepare(source, dest):
    require(digest(source) == SOURCE, "Expected pre-mod Diorama")
    entity = {"Id": "bb5b2a51-5ed1-4e37-a4cd-e85b2898eb57", "Template": "UnstableCore",
              "Components": {"BlockObject": {"Coordinates": {"X": 46, "Y": 37, "Z": 11}},
                             "UnstableCore": {"ExplosionRadius": 2}}}
    with zipfile.ZipFile(source) as original, zipfile.ZipFile(dest, "x", zipfile.ZIP_DEFLATED) as output:
        for name in original.namelist():
            data = original.read(name)
            if name == "world.json":
                key = b'"Entities":['
                require(data.count(key) == 1 and b'"UnstableCore"' not in data, "Unexpected world")
                data = data.replace(key, key + json.dumps(entity, separators=(",", ":")).encode() + b",")
            output.writestr(name, data)


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require("DEMOLITION complete" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed |wildfire_core_flash_unavailable", log, re.M),
        "Incomplete core trial")
    resume = (folder/"demolition").read_text() == "resume"
    if resume:
        require(source.name == "sample-2.timber" and (source.parent/"demolition").read_text() == "core",
                "Expected an in-flight core event")
    if "wildfire_terrain_refresh_verified" in log:
        require(log.count("wildfire_core_flash cells=4") == int(not resume), "Expected a single four-cell flash")
    peak = peak_heat = 0
    for tick in range(11):
        file = folder/("opening.timber" if not tick else f"sample-{tick}.timber")
        r = Reading(file)
        require(r.tick == tick + (2 if resume else 0), "Missed checkpoint")
        with zipfile.ZipFile(file) as archive:
            world = json.loads(archive.read("world.json"))
        cores = sum(e["Template"] == "UnstableCore" for e in world["Entities"])
        heat = max(v >> 4 & 15 for v in r.cells)
        smoke = max(v >> 3 & 7 for v in r.air)
        burning = sum(bool(v & 0xe000) for v in r.cells)
        peak = max(peak, smoke)
        peak_heat = max(peak_heat, heat)
        require(not burning, "Unexpected sustained fire on bare ground")
        terrain = world["Singletons"]["TerrainMap"]["Voxels"]["Array"]
        require(terrain.split().count("1") == (12576 if r.tick <= 1 else 12557 if r.tick == 2 else 12494),
                f"Unexpected hillside at step {r.tick}")
        if resume and r.tick <= 10:
            original = source.parent/f"sample-{r.tick}.timber"
            expected = Reading(original)
            with zipfile.ZipFile(original) as archive:
                previous = json.loads(archive.read("world.json"))
            require(terrain == previous["Singletons"]["TerrainMap"]["Voxels"]["Array"], "Crater changed")
            require(r.cells == expected.cells and r.air == expected.air,
                    f"Fields changed after restart at step {r.tick}")
        print(r.tick, "cores", cores, "heat", heat, "burning", burning, "smoke", smoke)
        if r.tick <= 1:
            require(cores == 1 and not heat and not smoke, "Unexpected initial state")
        else:
            require(not cores, "Core returned")
    require(peak_heat and peak and not heat and not smoke, "Core or plume did not clear")
    require(log.count("source=unstable_core ") == (0 if resume else 4), "Missing or replayed core effect")
    require("source=demolition_smoke" not in log, "Demolition entered core trial")


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
