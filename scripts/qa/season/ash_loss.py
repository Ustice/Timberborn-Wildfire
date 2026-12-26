"""Follow one native ash unit after its reserved flag disappears."""
import re
import sys
from dataclasses import dataclass
from pathlib import Path

import ash_injury
from ash import same_ash
from ash_balance import has_ash_claim, stock
from check import Reading, check_archive, check_player, digest, require
from deck import at, world


@dataclass(frozen=True)
class AshTrip:
    worker: str
    source_job: dict

    @property
    def good(self):
        return "ContaminatedAsh" if self.source_job.get("AshContamination", 0) else "FertileAsh"

    def check_assignment(self, worker, components, phase):
        manager = components.get("BehaviorManager", {})
        require(manager.get("RunningBehavior") == worker + ":AshHarvestBehavior" and
                manager.get("RunningExecutorId") == "AshHarvestExecutor" and
                manager.get("ReturnToBehavior") is False, "Gatherer lost control of the ash trip")
        # The walk timer advances and a demolished workplace reference can disappear.
        job = components.get("Wildfire.AshHarvestExecutor", {})
        require(job.get("Phase") == phase and job.get("Cell") == self.source_job["Cell"] and
                job.get("Target") == self.source_job["Target"] and
                job.get("AshContamination", 0) == self.source_job.get("AshContamination", 0),
                "Changed harvest trip")

    def check(self, rows, inventory):
        components = rows[self.worker]["Components"]
        self.check_assignment(self.worker, components, self.source_job["Phase"])
        unit = {"Good": self.good, "Amount": 1}
        cargo = components.get("GoodCarrier", {}).get("CarriedGood")
        require(cargo == {"GoodAmount": unit, "Type": "Uncountable"}, "Wrong native ash cargo")
        if inventory is None:
            require("GoodReserver" not in components, "Kept invalid reservation")
            return
        reservation = {"CapacityReservation": {
            "Inventory": inventory, "GoodAmount": unit, "FixedAmount": True, "ConsumeGood": False,
        }}
        require(components.get("GoodReserver") == reservation, "Wrong ash reservation")

    def check_warehouse(self, rows, store_id, allowed):
        store = rows[store_id]["Components"]
        require(store["SingleGoodAllower"]["AllowedGood"] == allowed, "Wrong warehouse filter")
        self.check(rows, store_id + ":Stockpile")


def check_opening(before, restored, mode):
    worker, = [k for k, e in before.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    job = before[worker]["Components"]["Wildfire.AshHarvestExecutor"]
    trip = AshTrip(worker, job)
    require(job["Phase"] == (5 if mode == "reload" else 4), "Expected a returning gatherer")
    require(stock(before) == [(worker, "BeaverAdult", "GoodCarrier", trip.good, 1)], "Wrong initial cargo")
    # A same-frame demolition save can still name the vanished flag.
    # Native reference loading drops just that obsolete identity.
    loaded_job = job.copy()
    if mode in ("immediate", "injury-reload") and "Workplace" in job:
        require(job["Workplace"] not in before, "Destination still exists")
        del loaded_job["Workplace"]
    require(loaded_job == restored[worker]["Components"]["Wildfire.AshHarvestExecutor"], "Changed harvest state")
    source_worker, loaded_worker = before[worker]["Components"], restored[worker]["Components"]
    require(source_worker["GoodCarrier"] == loaded_worker["GoodCarrier"], "Changed native hands")
    if mode == "resume":
        store = at(before, "MediumWarehouse.IronTeeth", 61, 69, 16)
        trip.check_warehouse(before, store["Id"], "Kohlrabi")
        trip.check(restored, None)
    else:
        inventory = None if mode in ("immediate", "injury-reload", "reload") else job["Workplace"] + ":Wildfire.FertileAshOutput"
        trip.check(before, inventory)
        trip.check(restored, inventory)
    return trip


def check_withdrawal(folder, start, before, store_id, trip, log):
    require("ASH filter reserved=True limit=0" in log, "Did not reproduce stale reservation")
    for step, allowed in (("rerouted", trip.good), ("withdrawn", "Kohlrabi")):
        file = folder/(step + ".timber")
        rows = world(file)[1]
        trip.check_warehouse(rows, store_id, allowed)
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
    loaded = Reading(opening, 128)
    require(same_ash(start, loaded) and stock(before) == stock(restored), "Reload changed ash")
    if mode.startswith("injury"):
        require((loaded.tick, loaded.time) == (start.tick, start.time), "Injury replay advanced on load")
    if mode in ("injury-delivery", "injury-hauler", "injury-hauler-reload"):
        ash_injury.check_delivery(folder, before, restored, start, mode)
        print("Injured gatherer in treatment, one ContaminatedAsh delivered by the district worker")
        return
    if mode == "pile":
        (_, template, component, good, units), = stock(restored)
        require((template, component, units) == ("RecoveredGoodStack", "Inventory:GoodStack", 1),
                "Missing loose unit")
        print("Pile and one", good, "survived reload")
        return

    trip = check_opening(before, restored, mode)
    worker, expected = trip.worker, trip.good
    file = folder/"after.timber"
    final = world(file)[1]
    end = Reading(file, 128)
    settled = final[worker]["Components"]
    require(same_ash(start, end) and "Wildfire.AshHarvestExecutor" not in settled and
            not has_ash_claim(settled), "Unfinished work or changed field")
    (target, template, kind, good, amount), = stock(final)
    require((good, amount) == (expected, 1), "Wrong ash deposit")
    if mode in ("remove", "injury-remove", "redirect", "blocked", "withdraw", "smoke"):
        flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)
        deleted = folder/"deleted.timber"
        rows = world(deleted)[1]
        trip.check(rows, None)
        snap = Reading(deleted, 128)
        require(flag["Id"] not in rows and flag["Id"] not in final, "Flag still present")
        require((snap.tick, snap.time) == (start.tick, start.time) and same_ash(start, snap) and
                stock(rows) == stock(before), "Destruction changed time or ash")
        if mode == "injury-remove":
            patient = ash_injury.check_before_demolition(folder, trip, restored, start)
            ash_injury.check_stranded(patient, rows[worker]["Components"])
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
            check_withdrawal(folder, start, before, store["Id"], trip, log)
    if mode == "injury":
        ash_injury.check_injuries(folder, trip, restored, final, start, end.tick)
    if mode in ("keep", "injury"):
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
            trip.check_warehouse(stage, receiver, expected)
            require(stock(stage) == stock(before) and same_ash(start, Reading(path, 128)),
                    "Changing destination changed the cargo or field ash")
    elif mode == "redirect":
        require(target == store["Id"] and kind == "Inventory:Stockpile", "Missed alternative storage")
    else:
        require(template == "RecoveredGoodStack" and kind == "Inventory:GoodStack", "Missing pile")
        if mode in ("reload", "immediate", "injury-reload"):
            require("Emptying hands due to failed reservation." in log, "Expected a stranded native carrier")
    if mode in ("injury-remove", "injury-reload"):
        opened = restored[worker]["Components"]
        ash_injury.check_released(settled)
        ash_injury.check_set_down(opened, final[target]["Components"])
        last = end.tick
        if mode == "injury-reload":
            ash_injury.check_stranded(before[worker]["Components"], opened)
            last = ash_injury.check_treatment(folder, worker, final, start, end.tick)
        ash_injury.check_fire_steps(folder, start.tick, last)
    print(mode, "verified. One", good, "at", template, "and no change to field ash.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
