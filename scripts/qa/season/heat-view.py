"""Check the heat overlay against an independent read of the paused fire."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, require


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    start = Reading(source)
    for name in ("opening", "after-view"):
        saved = Reading(folder/f"{name}.timber")
        require((saved.cells, saved.air, saved.tick, saved.time) ==
                (start.cells, start.air, start.tick, start.time), "Paused simulation changed")
    rows = re.findall(r"^HEATVIEW (\w+) active=(\w+) top=(\d+) columns=(\d+) peak=(\d+) display=(\w+)", log, re.M)
    require([r[0] for r in rows] == ["plain", "heat", "floor", "turned", "off"], "Missing comparison")
    for name, active, top, count, peak, display in rows:
        require((folder/f"{name}.png").is_file(), "Missing view")
        if name in ("plain", "off"):
            require(active == "False" and display == "None", "Heat still visible")
            continue
        require(active == "True" and display == "Flex", "Heat not shown")
        require(int(top) == 3 if name == "floor" else int(top) >= 15, "Unexpected level")
        heat = {i: c >> 4 & 15 for i, c in enumerate(start.cells[:(int(top)+1)*2500]) if c >> 4 & 15}
        require(int(count) == len({i % 2500 for i in heat}) and int(peak) == max(heat.values()), "Wrong projection")
        print(f"{name} verified at level {top} with {count} warm columns and peak {peak}")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
