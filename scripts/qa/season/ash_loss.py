"""Follow one native ash unit after its reserved flag disappears."""
import re
import sys
from pathlib import Path

from ash import same_ash
from check import Reading, check_archive, check_player, digest, require
from deck import at, world


def stock(rows):
    result = []
    for key, row in rows.items():
        for component, part in row["Components"].items():
            if component.startswith("Inventory:"):
                goods = part.get("Storage", {}).get("Goods", [])
            elif component == "GoodCarrier":
                goods = [part.get("CarriedGood", {}).get("GoodAmount", {})]
            else:
                continue
            for good in goods:
                if good.get("Good") in ("FertileAsh", "ContaminatedAsh"):
                    result.append((key, row["Template"], component, good["Good"], good["Amount"]))
    return result


def audit(folder, source):
    check_archive(folder)
    check_player(folder)
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    mode = (folder/"ash-loss").read_text()
    before = world(source)[1]
    opening = folder/"opening.timber"
    restored = world(opening)[1]
    start = Reading(source, 128)
    require(same_ash(start, Reading(opening, 128)) and stock(before) == stock(restored), "Reload changed ash")
    if mode == "pile":
        (_, template, component, good, units), = stock(restored)
        require((template, component, good, units) == ("RecoveredGoodStack", "Inventory:GoodStack", "FertileAsh", 1),
                "Missing loose unit")
        print("Pile and one fertile ash survived reload")
        return

    worker, = [k for k, e in before.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    require(stock(before) == [(worker, "BeaverAdult", "GoodCarrier", "FertileAsh", 1)], "Wrong initial cargo")
    for name in ("GoodCarrier", "GoodReserver", "Wildfire.AshHarvestExecutor"):
        require(before[worker]["Components"].get(name) == restored[worker]["Components"].get(name), "Changed " + name)
    file = folder/"after.timber"
    final = world(file)[1]
    settled = final[worker]["Components"]
    require(same_ash(start, Reading(file, 128)) and "Wildfire.AshHarvestExecutor" not in settled and
            "FertileAsh" not in str(settled.get("GoodReserver")), "Unfinished work or changed field")
    (target, template, kind, good, amount), = stock(final)
    require((good, amount) == ("FertileAsh", 1), "Wrong ash deposit")
    if mode == "keep":
        flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)
        require(target == flag["Id"] and kind == "Inventory:Wildfire.FertileAshOutput", "Missed ordinary delivery")
    else:
        require(template == "RecoveredGoodStack" and kind == "Inventory:GoodStack", "Missing pile")
        if mode == "remove":
            require(at(before, "GathererFlag.IronTeeth", 59, 65, 16)["Id"] not in final, "Flag still present")
        else:
            require(before[worker]["Components"]["Wildfire.AshHarvestExecutor"]["Phase"] == 5 and
                    "Emptying hands due to failed reservation." in log, "Expected a stranded native carrier")
    print(mode, "verified. One fertile ash at", template, "and no change to field ash.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
