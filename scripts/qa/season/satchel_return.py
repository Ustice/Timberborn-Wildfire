"""Withdraw a booked return on reload, then let a working farm recover."""
import json
import re
import sys
import zipfile
from pathlib import Path

from ash_balance import stock, total_ash
from check import Reading, check_archive, check_player, digest, require
from crop import SATCHEL, UNIT
from deck import at, world
from harvest import check_offer

ASH = UNIT["Good"]
RECOVERY = "Wildfire.FertilizerRecovery"


def check_plots(path, reading):
    with zipfile.ZipFile(path) as archive:
        orders = json.loads(archive.read("world.json"))["Singletons"]["WildfireFertilizeDesignations"]
    require(orders["Maintained"] == "271296,271297,271424", f"{path.name} changed the maintained plots")
    require([reading.air[i] >> 9 & 63 for i in (271296, 271297, 271424, 271425)] == [1, 1, 1, 0],
            f"{path.name} changed the treatments or applied the cancelled dose")


def check_step(path, worker, store, total):
    step = path.stem
    rows = world(path)[1]
    reading = Reading(path, 128)
    check_plots(path, reading)
    # A gatherer may pick up unrelated ash during the farmer's next job.
    cargo = stock(rows)
    require(total_ash(reading, cargo) == total, f"{step} lost or created ash")
    destination = rows[store]["Components"]
    allowed = destination.get("SingleGoodAllower", {}).get("AllowedGood")
    require(allowed == (None if step in ("closed", "waiting") else ASH), f"{step} wrong warehouse filter")
    held = [(owner, kind, good, n) for owner, _, kind, good, n in cargo if owner in (worker, store)]
    expected = (store, "Inventory:Stockpile") if step == "end" else (worker, SATCHEL)
    require(held == [(*expected, ASH, 1)], f"{step} wrong holder for the cancelled dose")

    check_farmer(rows[worker]["Components"], worker, store, step)


def check_farmer(farmer, worker, store, step):
    manager = farmer["BehaviorManager"]
    booking = farmer.get("GoodReserver", {})
    target = store + ":Stockpile"
    root = worker + ":FertilizerRecoveryRoot"
    executor = "FertilizerRecoveryExecutor"
    if step in ("waiting", "end"):
        require(RECOVERY not in farmer and manager.get("RunningBehavior") != root and
                manager.get("RunningExecutorId") != executor, f"{step} kept the return job")
        for claim in booking.values():
            require(claim.get("Inventory") != target and claim.get("GoodAmount", {}).get("Good") != ASH,
                    f"{step} kept a stale return")
        if step == "waiting":
            require(manager.get("RunningBehavior") == worker + ":YieldRemoverBehavior" and
                    manager.get("RunningExecutorId") == "RemoveYieldExecutor" and manager.get("ReturnToBehavior") is False,
                    "Waiting for storage blocked the farmer's next harvest")
            check_offer(farmer, dict(Good="Kohlrabi", Amount=2))
        return

    job = farmer.get(RECOVERY, {})
    require(job.get("Active") is True and job.get("Destination") == target and
            manager.get("RunningBehavior") == root and manager.get("RunningExecutorId") == executor and
            manager.get("ReturnToBehavior") is False, f"{step} lost the return job")
    slot = {"Inventory": target, "GoodAmount": UNIT, "FixedAmount": True, "ConsumeGood": False}
    require(booking == {"CapacityReservation": slot} and not farmer.get("GoodCarrier"),
            f"{step} missing the exact return reservation")


def check_rebooking(log, *, filter_only=False):
    # Older filter trials sometimes recorded capacity changes before the
    # blocked mode existed. Validate those events whenever they are present.
    if filter_only and not re.search(r"^SATCHEL ", log, re.M):
        print("Legacy filter trial without capacity events. Checking saved reservations only.")
        return
    # Both a release and a replacement can happen between two saved readings.
    changes = re.findall(r"^SATCHEL held=(\d+) stock=(\d+)\b", log, re.M)
    require(changes == [("1", "0"), ("0", "0")],
            f"Expected one booking and one release after reopening, observed {changes}")


def audit(folder, source):
    check_archive(folder)
    check_player(folder)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    require("SEASON end" in log and not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Incomplete trial or native error")
    check_rebooking(log, filter_only=(folder / "crop").read_text().strip() == "satchel-return")
    rows = world(source)[1]
    cargo = stock(rows)
    (worker, _, kind, good, n), = cargo
    require((kind, good, n) == (SATCHEL, ASH, 1), "Expected a cancelled dose in a satchel")
    store = at(rows, "MediumWarehouse.IronTeeth", 61, 69, 16)["Id"]
    total = total_ash(Reading(source, 128), cargo)
    for step in ("loaded", "closed", "waiting", "rebooked", "end"):
        check_step(folder / (step + ".timber"), worker, store, total)
    print(f"Farmer resumed harvesting, rebooked and returned one dose. {total} ash conserved.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
