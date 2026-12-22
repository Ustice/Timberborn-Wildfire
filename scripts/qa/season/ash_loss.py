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


def check_warehouse(rows, store_id, worker, expected, allowed):
    store = rows[store_id]["Components"]
    require(store["SingleGoodAllower"]["AllowedGood"] == allowed, "Wrong warehouse filter")
    seat = rows[worker]["Components"]["GoodReserver"]["CapacityReservation"]
    require(seat["Inventory"] == store_id + ":Stockpile" and
            seat["GoodAmount"] == {"Good": expected, "Amount": 1}, "Expected one reservation at the warehouse")


def check_withdrawal(folder, start, before, store_id, worker, expected, log):
    require("ASH filter reserved=True limit=0" in log, "Did not reproduce stale reservation")
    for step, allowed in (("rerouted", expected), ("withdrawn", "Kohlrabi")):
        file = folder/(step + ".timber")
        rows = world(file)[1]
        check_warehouse(rows, store_id, worker, expected, allowed)
        require(same_ash(start, Reading(file, 128)) and stock(rows) == stock(before), "Filter changed ash")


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
        require((template, component, units) == ("RecoveredGoodStack", "Inventory:GoodStack", 1),
                "Missing loose unit")
        print("Pile and one", good, "survived reload")
        return

    worker, = [k for k, e in before.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    job = before[worker]["Components"]["Wildfire.AshHarvestExecutor"]
    expected = "ContaminatedAsh" if job.get("AshContamination", 0) else "FertileAsh"
    require(stock(before) == [(worker, "BeaverAdult", "GoodCarrier", expected, 1)], "Wrong initial cargo")
    # A same-frame demolition save can still name the vanished flag.
    # Native reference loading drops just that obsolete identity.
    loaded_job = job.copy()
    if mode == "immediate" and "Workplace" in job:
        require(job["Workplace"] not in before, "Destination still exists")
        del loaded_job["Workplace"]
    require(loaded_job == restored[worker]["Components"]["Wildfire.AshHarvestExecutor"], "Changed harvest state")
    source_worker, loaded_worker = before[worker]["Components"], restored[worker]["Components"]
    require(source_worker["GoodCarrier"] == loaded_worker["GoodCarrier"], "Changed native hands")
    if mode == "resume":
        store = at(before, "MediumWarehouse.IronTeeth", 61, 69, 16)
        check_warehouse(before, store["Id"], worker, expected, "Kohlrabi")
        require("GoodReserver" not in loaded_worker, "Kept invalid reservation")
    else:
        require(source_worker.get("GoodReserver") == loaded_worker.get("GoodReserver"), "Changed reservation")
    file = folder/"after.timber"
    final = world(file)[1]
    settled = final[worker]["Components"]
    require(same_ash(start, Reading(file, 128)) and "Wildfire.AshHarvestExecutor" not in settled and
            "Ash" not in str(settled.get("GoodReserver")), "Unfinished work or changed field")
    (target, template, kind, good, amount), = stock(final)
    require((good, amount) == (expected, 1), "Wrong ash deposit")
    if mode in ("remove", "redirect", "blocked", "withdraw", "smoke"):
        flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)
        deleted = folder/"deleted.timber"
        rows = world(deleted)[1]
        snap = Reading(deleted, 128)
        require(flag["Id"] not in rows and flag["Id"] not in final, "Flag still present")
        require((snap.tick, snap.time) == (start.tick, start.time) and same_ash(start, snap) and
                stock(rows) == stock(before), "Destruction changed time or ash")
    if mode in ("blocked", "redirect", "withdraw", "smoke"):
        store = at(before, "MediumWarehouse.IronTeeth", 61, 69, 16)
        previous = store["Components"]
        opened = rows[store["Id"]]["Components"]
        food = [{"Good": "Kohlrabi", "Amount": 106}]
        require(previous["Inventory:Stockpile"]["Storage"]["Goods"] == food and
                opened["SingleGoodAllower"]["AllowedGood"] == expected, "Wrong warehouse filter or initial stock")
        goods = opened.get("Inventory:Stockpile", {}).get("Storage", {}).get("Goods", [])
        require(goods == (food if mode == "blocked" else []), "Unexpected warehouse contents")
        if mode == "withdraw":
            check_withdrawal(folder, start, before, store["Id"], worker, expected, log)
    if mode == "keep":
        flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)
        require(target == flag["Id"] and kind == "Inventory:Wildfire.FertileAshOutput", "Missed ordinary delivery")
    elif mode == "smoke":
        added, = [key for key, row in rows.items() if key not in before and row["Template"] == "SmallWarehouse.IronTeeth"]
        warehouses = {added, store["Id"]}
        require(target in warehouses and kind == "Inventory:Stockpile", "Missed alternate storage")
        first, = warehouses - {target}
        for name, receiver in (("first", first), ("alternate", target)):
            path = folder / (name + ".timber")
            stage = world(path)[1]
            check_warehouse(stage, receiver, worker, expected, expected)
            require(stock(stage) == stock(before) and same_ash(start, Reading(path, 128)),
                    "Changing destination changed the cargo or field ash")
    elif mode == "redirect":
        require(target == store["Id"] and kind == "Inventory:Stockpile", "Missed alternative storage")
    else:
        require(template == "RecoveredGoodStack" and kind == "Inventory:GoodStack", "Missing pile")
        if mode in ("reload", "immediate"):
            require(job["Phase"] == (5 if mode == "reload" else 4) and
                    "Emptying hands due to failed reservation." in log, "Expected a stranded native carrier")
    print(mode, "verified. One", good, "at", template, "and no change to field ash.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
