"""Follow both grades when the only warehouse initially takes the wrong one."""
from pathlib import Path
import sys

from ash import field, stock
from ash_team import gatherer_balance
from check import Reading, check_archive, check_package, digest, require
from deck import at, world


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong source")
    log = (folder/"game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    for stage in ("different", "matching"):
        path = folder / (stage + ".timber")
        _, entities = world(path)
        flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)["Components"]
        store = at(entities, "MediumWarehouse.IronTeeth", 61, 69, 16)["Components"]
        ground = field(Reading(path, 128))
        totals, _ = gatherer_balance(entities)
        require(totals["ContaminatedAsh"] == 20, "Unexpected contaminated ash total")
        require(ground + totals["FertileAsh"] == 41, "Fertile ash lost or duplicated")
        goods = store.get("Inventory:Stockpile", {}).get("Storage", {}).get("Goods", [])
        held = flag.get("Inventory:Wildfire.FertileAshOutput", {}).get("Storage", {}).get("Goods", [])
        batch = [{"Good": "ContaminatedAsh", "Amount": 20}]
        require(flag["GatherablePrioritizer"]["PrioritizedGatherable"] == "FertileAshField", "Priority changed")
        grade = store["SingleGoodAllower"]["AllowedGood"]
        print(stage, grade, goods, held, ground)
        if stage == "different":
            require(grade == "FertileAsh" and not goods and held == batch and ground == 41, "Expected a full flag")
        else:
            require(grade == "ContaminatedAsh" and goods == batch and stock(entities) > 0 and ground < 41,
                    "Haulers did not clear the flag or gathering did not resume")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
