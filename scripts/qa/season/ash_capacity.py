"""A flag with no plants should report a full ash bin across a shift change."""
from pathlib import Path
import sys

from ash import field, stock
from ash_team import accounts
from check import Reading, check_archive, check_package, digest, require
from deck import at, world


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong source")
    log = (folder/"game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    for stage in range(1, 6):
        path = folder/f"stock-{stage}.timber"
        _, entities = world(path)
        units, trips = accounts(entities)
        ground = field(Reading(path, 128))
        expected = 18 if stage == 5 else 20
        require(f"ASH_CAP stage={stage} work={stage != 2} stock=20 warn=False empty=False" in log,
                f"Wrong shift, idle warning or empty inventory at checkpoint {stage}")
        require(not trips and units == stock(entities) == expected, "Expected all fertile ash in the flag")
        require(ground == (41 if stage < 4 else 40), "Expected one replacement after freeing space")
        if stage == 5:
            flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)
            goods = {g["Good"]: g["Amount"] for key, inv in flag["Components"].items()
                     if key.startswith("Inventory:") for g in inv.get("Storage", {}).get("Goods", [])}
            require(goods == {"FertileAsh": 18, "ContaminatedAsh": 2, "Berries": 3}, "Missing mixed stock")
        print(stage, "ground", ground, "fertile stock", units)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
