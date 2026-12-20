"""Compare the real cursor preview with the placed platform before construction."""
from pathlib import Path
import sys

from ash import field, same_ash
from district import world
from check import Reading, check_archive, check_package, digest, require


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong copy")
    log = (folder/"game.log").read_text()
    require("ASH_CLEAR unfinished=True" in log and "Exception:" not in log and "SEASON failed" not in log,
            "Missing unfinished site or native error")
    hover, placed, cleared = [Reading(folder/(name+".timber"), 128) for name in ("hover", "placed", "cleared")]
    origin = 66 + 128 * (51 + 128 * 16)
    require(same_ash(hover, placed) and (hover.air[origin] >> 9 & 63) == 1, "Preview consumed the pile")
    changes = {i: (a >> 9 & 63, b >> 9 & 63) for i, (a, b) in enumerate(zip(placed.air, cleared.air))
               if (a ^ b) & (63 << 9)}
    print("changes", changes)
    stacked = (folder/"collect-ash").read_text() == "stacked"
    destination = 70 + 128 * (53 + 128 * 16) if stacked else 63 + 128 * (52 + 128 * 16)
    require(field(hover) == field(cleared) == 41 and
            changes == {origin: (1, 0), destination: (1, 2) if stacked else (0, 1)},
            "Expected one intact relocation")
    for name, tile in (("placed", origin), ("cleared", destination)):
        snapshot = world(folder/(name+".timber"))["Singletons"]["WildfireRuntime"]["Snapshot"]
        days = [row.split("\t")[-1] for row in snapshot.splitlines() if row.startswith(f"ASH\t{tile}\t")]
        require(days == ["216"], "Moving ash reset its decay date")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
