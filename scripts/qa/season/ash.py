"""Follow the unedited ash field after an Iron Teeth grove burn."""
import re
from pathlib import Path

from check import Reading, check_archive, digest, require
from deck import at, world


def stock(entities):
    flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)
    inventory = flag["Components"].get("Inventory:Wildfire.FertileAshOutput", {})
    return sum(g["Amount"] for g in inventory.get("Storage", {}).get("Goods", []) if g["Good"] == "FertileAsh")


def field(reading):
    return sum((word >> 9) & 7 for word in reading.air)


def check_first_delivery(folder, start, before):
    carrying = folder / "carrying.timber"
    delivered = folder / "delivered.timber"
    _, in_transit = world(carrying)
    _, after = world(delivered)
    flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)["Id"]
    worker, = [e for e in in_transit.values() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    c = worker["Components"]
    job = c["Wildfire.AshHarvestExecutor"]
    unit = {"Good": "FertileAsh", "Amount": 1}
    require(job["Phase"] == 4 and job["Workplace"] == flag, "Wrong harvest destination")
    require(c["GoodCarrier"]["CarriedGood"]["GoodAmount"] == unit, "Missing native cargo")
    seat = c["GoodReserver"]["CapacityReservation"]
    require(seat["Inventory"] == flag + ":Wildfire.FertileAshOutput" and seat["GoodAmount"] == unit,
            "Wrong capacity reservation")
    require(stock(in_transit) == 0 and stock(after) == 1, "Expected first deposit")
    released = after[worker["Id"]]["Components"]
    require("Wildfire.AshHarvestExecutor" not in released and
            "FertileAsh" not in str(released.get("GoodCarrier")) and
            "FertileAsh" not in str(released.get("GoodReserver")), "Unreleased cargo")
    for file in (carrying, delivered):
        read = Reading(file, 128)
        changes = [(i, ((a >> 9) & 7) - ((b >> 9) & 7))
                   for i, (a, b) in enumerate(zip(start.air, read.air)) if ((a ^ b) >> 9) & 7]
        require(changes == [(job["Cell"], 1)], "Ash removal differs from cargo")
    print("First receipt verified at", job["Cell"])


def check_return(folder, log, source):
    require("ASH returned after reload" in log and "ASH phase=Returning stored=0" in log, "Missing return")
    expected, before = world(source)
    restored, opening = world(folder / "opening.timber")
    require(expected == restored and stock(opening) == 0, "Changed field or stock")
    worker, = [key for key, e in before.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    for component in ("GoodCarrier", "GoodReserver", "Wildfire.AshHarvestExecutor"):
        require(before[worker]["Components"][component] == opening[worker]["Components"][component],
                "Changed " + component)
    delivered = folder / "delivered.timber"
    _, final = world(delivered)
    require(stock(final) == 1 and field(Reading(delivered, 128)) == field(Reading(source, 128)) == 40,
            "Deposit changed the field or lost cargo")
    require("FertileAsh" not in str(final[worker]["Components"].get("GoodCarrier")) and
            "FertileAsh" not in str(final[worker]["Components"].get("GoodReserver")), "Cargo still held")
    print("Returning job, cargo and reservation matched. One delivered after restart.")


def audit(folder, source, *, blocked=False):
    check_archive(folder)
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Input changed")
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    if (folder / "collect-ash").read_text() == "return":
        return check_return(folder, log, source)
    observed, marker, _ = log.partition("SEASON finished day=219")
    require(marker, "Incomplete watch")
    require("ASH selected workers=18 stored=0" in observed, "Unexpected gatherer")
    opening = folder / "opening.timber"
    first, before = world(opening)
    require(first == world(source)[0] and stock(before) == 0, "Wrong reload")
    start = Reading(opening, 128)
    end = Reading(folder / "end.timber", 128)
    require(not any((v >> 9) & 7 and (v >> 12) & 7 for v in start.air), "Unexpected tainted deposit")
    require(start.day == 218 and start.tick == 1443 and field(start) == 41, "Wrong opening field")
    require(end.time - start.time == 768 and end.tick == 1904 and end.phase == 4_000_000, "Incomplete day")
    steps = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched game_update_id=\d+ tick=(\d+) ", observed, re.M)]
    require(steps == list(range(start.tick + 1, end.tick + 1)), "Fire step gap")
    for tag in ("opening", "carrying", "delivered", "end"):
        file = folder / (tag + ".timber")
        if file.exists():
            state = Reading(file, 128)
            print(tag, state.tick, "field", field(state), "flag", stock(world(file)[1]))
    if blocked:
        require("reason=unsafe_route" in observed and "ASH phase=" not in observed and
                stock(world(folder / "end.timber")[1]) == 0, "Unexplained idle day")
        require(field(end) == 41, "Blocked day lost ash")
        print("No trip. Route rejected.")
        return
    check_first_delivery(folder, start, before)
    require(field(end) == 40 and stock(world(folder / "end.timber")[1]) == 1, "Unexpected final ash balance")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=Path)
    parser.add_argument("source", type=Path)
    parser.add_argument("--blocked", action="store_true", help="Audit the archived pre-fix control")
    args = parser.parse_args()
    audit(args.folder, args.source, blocked=args.blocked)
