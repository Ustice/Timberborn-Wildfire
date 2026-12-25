"""Follow the injured Warden across a dawn reload without repeating the effect."""
import math
import re
import sys
from pathlib import Path

import injury
from bell_water import audit_water
from check import Reading, check_archive, digest, require
from district import world
from grove import cargo
from ironfire import audit_day
from saved_stock import stock


def parent(previous):
    check_archive(previous)
    injury.audit(previous)
    state = Reading(previous / "end.timber", 128)
    require(state.time == 217 * 768 and state.tick == 982, "Expected the first dawn after injury")
    return injury.check_response((previous / "game.log").read_text(),
                                 (previous / "injure-warden").read_text().capitalize())[0]["id"]


def prepare(path, previous):
    (path / "follow-warden").write_text(parent(previous))


def recovery_history(log, subject):
    rows = []
    credit = None
    for line in log.splitlines():
        if line.startswith("WARDEN_INJURY "):
            row = dict(item.split("=", 1) for item in line.split()[1:])
            require(row["stage"] == "reload" and row["id"] == subject, "Changed subject")
            rows.append(row)
        elif line.startswith("wildfire_water_return "):
            require(credit is None, "Duplicate water return")
            match = re.fullmatch(r"wildfire_water_return resident=(\S+) destination=(\S+) "
                                 r"units=1 before=(\d+) after=(\d+)", line)
            require(match, "Expected one unit of water returned")
            resident, destination, before, after = match.groups()
            require(resident == subject, "Water returned by a different resident")
            require(int(after) == int(before) + 1, "Storage did not gain one water")
            # A deposit happens between observations. Record the index of the next one.
            credit = len(rows), destination, int(after)
    require(credit is not None, "Missing water return")
    return rows, credit


def check_return(log, subject, frames):
    rows, (credited, destination, after) = recovery_history(log, subject)
    require([int(r["tick"]) for r in rows] == list(frames), "Missing resident readings")
    require(rows and rows[0]["equipment"] == "1,0,0" and float(rows[0]["points"]) < 0,
            "Missing loaded patient")
    healed = next((i for i, r in enumerate(rows) if float(r["points"]) == 0), None)
    require(healed is not None, "No recovery")
    require(all(r["equipment"] == "1,0,0" and r["recovery"] == "Idle" for r in rows[:healed]),
            "Started water return before recovery")
    require(all(r["recovery"] == "Idle" or r["critical"] == "False" for r in rows),
            "Tried to return during a critical need")
    require(all(r["phase"] == "Idle" for r in rows), "Unexpected Warden response")
    empty = next((i for i, r in enumerate(rows) if r["equipment"] == "0,0,0"), None)
    require(empty is not None and empty > healed, "No delivery after recovery")
    require(any(r["recovery"] == "Returning" for r in rows[healed:empty]), "No observed return walk")
    require(all(r["equipment"] == "1,0,0" for r in rows[:empty]) and
            all(r["equipment"] == "0,0,0" for r in rows[empty:]), "Unexpected equipment change")
    require(all(r["assigned"] == "False" for r in rows[:empty]), "Loaded resident assigned to the station")
    require(credited == empty, "Storage credit did not coincide with the equipment emptying")
    print("Healed", rows[healed]["tick"], "returned", rows[empty]["tick"], "to", destination)
    return destination, after


def treatment_bed(entities, subject):
    resident = entities[subject]["Components"]
    manager = resident["BehaviorManager"]
    owner, _, behavior = manager.get("RunningBehavior", "").partition(":")
    bed = entities.get(owner, {})
    require(bed.get("Template") == "MedicalBed.IronTeeth" and behavior == "AttractionNeedBehavior"
            and manager.get("RunningExecutorId") == "ApplyEffectExecutor", "Expected native bed treatment")
    tile = bed["Components"]["BlockObject"]["Coordinates"]
    position = resident["Character"]["Position"]
    # World Y is elevation. Native block coordinates use Z for elevation.
    require(tuple(math.floor(position[axis]) for axis in "XZY") == tuple(tile[axis] for axis in "XYZ"),
            "Resident is away from the bed")
    return owner


def saved_bed(file, subject):
    return treatment_bed({e["Id"]: e for e in world(file)["Entities"]}, subject)


def check_binding(file, subject, assigned):
    entities = world(file)["Entities"]
    resident, = [e["Components"] for e in entities if e["Id"] == subject]
    binding = resident["Wildfire.BorrowedReturn"]
    require(binding["Assigned"] == assigned and binding.get("WardenTank", False) == assigned,
            "Wrong return binding or gear")
    if not assigned:
        inventory = resident.get("Inventory:Wildfire.WardenEquipment", {})
        require(not inventory.get("Storage", {}).get("Goods"), "Saved equipment still loaded")
        require(not any(n["Name"] == "Injury" and n["Points"] != 0
                        for n in resident["NeedManager"]["Needs"]), "Saved injury still active")


def audit_patient(path, previous):
    """The original injury archives predate observation of district inventories."""
    check_archive(path)
    subject = parent(previous)
    require((path / "follow-warden").read_text() == subject and not (path / "injure-warden").exists(),
            "Unexpected follow-up mode")
    source = previous / "end.timber"
    require(digest(source) == digest(path / "copy" / (path.name + ".timber")), "Different input")
    opening = path / "opening.timber"
    require(injury.saved_state(source, subject) == injury.saved_state(opening, subject) and
            cargo(source) == cargo(opening), "Changed injury or cargo at reload")
    checkpoints = [previous / f"fire-{t}.timber" for t in (637, 697, 797, 947)]
    beds = {saved_bed(f, subject) for f in [*checkpoints, source, opening]}
    require(len(beds) == 1, "Treatment bed changed across incident saves or reload")
    log, frames = audit_day(path, source, 217, 3, 982, 982)
    delivery = check_return(log, subject, frames)
    check_binding(opening, subject, True)
    check_binding(path / "end.timber", subject, False)
    return subject, delivery


TANK_CAPACITY = {"SmallTank.IronTeeth": 30, "MediumTank.IronTeeth": 300}


def tanks(entities):
    # Empty stockpiles may be omitted from the save. Keep their owning tank.
    stores = {e["Id"].replace("-", ""): e for e in entities if e["Template"] in TANK_CAPACITY}
    templates = {key: e["Template"] for key, e in stores.items()}
    levels = {key: stock(e, "Stockpile").get("Water", 0) for key, e in stores.items()}
    return templates, levels


def check_delivery(lines, before, after, subject, delivery):
    templates, opening = tanks(before)
    final, closing = tanks(after)
    require(templates == final, "District tanks changed during recovery")
    limits = {key: TANK_CAPACITY[name] for key, name in templates.items()}
    actor = subject.replace("-", "")
    flow = audit_water(lines, opening, closing, capacities=limits, allow_tank=False, loaded_workers={actor})
    receipts = flow.single_returns()
    require(not flow.pickups and not flow.throws and not flow.carried and receipts.keys() == {actor},
            "Expected only the former Warden's return")
    receipt = receipts[actor]
    require((templates[receipt.tank], receipt.after) == delivery, "Tank credit disagrees with patient history")


def audit(path, previous):
    subject, delivery = audit_patient(path, previous)
    lines = (path / "bell-water.txt").read_text().splitlines()
    check_delivery(lines, world(path / "opening.timber")["Entities"], world(path / "end.timber")["Entities"],
                   subject, delivery)


if __name__ == "__main__":
    {"prepare": prepare, "audit": audit}[sys.argv[1]](*map(Path, sys.argv[2:]))
