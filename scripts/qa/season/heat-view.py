"""Check the heat overlay against an independent read of the paused fire."""
import json
from pathlib import Path
import zipfile
import re
import sys

from check import Reading, check_archive, digest, require


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    plume = (folder/"heat-view").read_text().strip() == "plume"
    size = 128 if plume else 50
    start = Reading(source, size)
    with zipfile.ZipFile(source) as archive:
        terrain = json.loads(archive.read("world.json"))["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    # On loading the pinned mid-step Iron Teeth save the native day clock
    # snaps from 142/768 to 141/768 before the first UI interaction.
    if plume:
        require(start.time == 216 * 768 + 142, "Unexpected Iron Teeth clock")
    paused_time = 216 * 768 + 141 if plume else start.time
    for name in ("opening", "after-view"):
        saved = Reading(folder/f"{name}.timber", size)
        require((saved.cells, saved.air, saved.tick, saved.phase, saved.time) ==
                (start.cells, start.air, start.tick, start.phase, paused_time), "Paused simulation changed")
    if plume:
        fades = re.findall(r"^SMOKEFADE (\w+) fade=(\w+) heat=(\w+)", log, re.M)
        require(fades == [("full", "False", "False"), ("faded", "True", "False"), ("normal", "False", "False")],
                "Smoke opacity sequence did not leave the diagnostic map closed")
        for name, *_ in fades:
            require((folder/f"{name}.png").is_file(), "Missing smoke opacity comparison")
        column = [(a >> 3 & 7, a >> 6 & 7, z)
                  for z, a in enumerate(start.air[65 + 54 * size::size * size]) if a & 56]
        density = max(column, key=lambda r: (r[0], r[2]))
        toxic = max(column, key=lambda r: (r[1], r[2]))
        pair = re.findall(r"^PLUMEPICK x=65 y=54 smoke=([\d,]+) taint=([\d,]+)$", log, re.M)
        require(density[2] != toxic[2] and pair == [tuple(",".join(map(str, r)) for r in (density, toxic))],
                "Lost a plume height")
    else:
        picks = re.findall(r"^HEATPICK (\w+) x=(\d+) y=(\d+) z=(\d+) heat=(\d+)", log, re.M)
        peak, level = max((start.cells[41 + 20*50 + z*2500] >> 4 & 15, z) for z in range(6, 33))
        require(picks == [(name, "41", "20", str(level), str(peak)) for name in ("heat", "turned")],
                "Hover moved to a different cell")
        advanced = Reading(folder/"advanced.timber")
        require(advanced.tick > start.tick and advanced.cells != start.cells, "Expected a changing fire")
    rows = re.findall(r"^HEATVIEW (\w+) active=(\w+) top=(\d+) columns=(\d+) peak=(\d+) display=(\w+)", log, re.M)
    markers = re.findall(r"^HEATMARK (\w+) columns=(\d+) peak=(\d+)", log, re.M)
    extra = []
    if (folder/"heat-view").read_text().strip() == "air":
        extra = ["smoke", "lowSmoke", "taint", "restored"]
        picks = re.findall(r"^AIRPICK x=(\d+) y=(\d+) z=(\d+) smoke=(\d+) taint=(\d+)", log, re.M)
        if markers:
            extra = ["lowHeat", "smoke", "lowSmoke", "restoredAir", "restored"]
            require([name for name, *_ in markers] == [r[0] for r in rows if r[1] == "True"],
                    "Missing marker sample")
        elif any(row[0] == "fire" for row in rows):
            extra = ["fire", "lowFire", *extra]
        density, z, taint = max((a >> 3 & 7, z, a >> 6 & 7)
                                for z, a in enumerate(start.air[38+23*50::2500]) if z >= 6)
        require(picks == [("38", "23", str(z), str(density), str(taint))], "Wrong smoke hover")
    expected = ["plume", "under"] if plume else ["plain", "heat", *extra, "floor", "buried", "turned", "off", "advanced"]
    require([r[0] for r in rows] == expected, "Missing comparison")
    if plume:
        require([name for name, *_ in markers] == expected, "Missing plume markers")
    winds = re.findall(r"^HEATWIND (\w+) percent=(\d+) dx=(\S+) dy=(\S+) alignment=(\S+)", log, re.M)
    require([name for name, *_ in winds] == [r[0] for r in rows if r[1] == "True"],
            "Missing wind readout on a visible layer")
    require(all(float(alignment) >= .9238 for *_, alignment in winds), "Arrow points away from the wind")
    paused = {name: (round(float(x), 2), round(float(y), 2)) for name, _, x, y, _ in winds if name != "advanced"}
    if not plume:
        require(paused["heat"] != paused["turned"], "Arrow did not rotate with the paused map")
    for name, active, top, count, peak, display in rows:
        require((folder/f"{name}.png").is_file(), "Missing view")
        if name in ("plain", "off"):
            require(active == "False" and display == "None", "Heat still visible")
            continue
        require(active == "True", "Heat toggle cleared")
        cut = {"under": 15, "floor": 5, "lowHeat": 5, "lowFire": 5, "lowSmoke": 5, "buried": 3}.get(name)
        require(int(top) == cut if cut is not None else int(top) >= 15, "Unexpected level")
        snapshot = advanced if name == "advanced" else start
        end = (int(top)+1)*size*size
        if name in ("fire", "lowFire"):
            values = [c >> 13 if c & 15 else 0 for c in snapshot.cells[:end]]
        elif name in ("smoke", "lowSmoke", "restoredAir", "plume", "under"):
            values = [a >> 3 & 7 for a in snapshot.air[:end]]
        elif name == "taint":
            values = [a >> 6 & 7 if a & 56 else 0 for a in snapshot.air[:end]]
        else:
            values = [c >> 4 & 15 for c in snapshot.cells[:end]]
        exposed = {i: v for i, v in enumerate(values) if v and (i >= len(terrain) or terrain[i] == "0")}
        overlay = {}
        if markers:
            if name in ("smoke", "lowSmoke", "restoredAir", "plume", "under"):
                marks = [a >> 6 & 7 if a & 56 else 0 for a in snapshot.air[:end]]
            else:
                marks = [c >> 13 if c & 15 else 0 for c in snapshot.cells[:end]]
            overlay = {i: v for i, v in enumerate(marks) if v and (i >= len(terrain) or terrain[i] == "0")}
            _, marked, strongest = next(r for r in markers if r[0] == name)
            require(int(marked) == len({i % (size*size) for i in overlay}) and
                    int(strongest) == max(overlay.values(), default=0), f"Wrong markers in {name}")
        require(display == ("Flex" if exposed or overlay else "None"), "Wrong visibility")
        require(int(count) == len({i % (size*size) for i in exposed}) and int(peak) == max(exposed.values(), default=0),
                f"{name} projected {count} columns at peak {peak}, expected {len({i % (size*size) for i in exposed})} at {max(exposed.values(), default=0)}")
        print(f"{name} verified at level {top} with {count} columns and peak {peak}")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
