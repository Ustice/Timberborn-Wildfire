"""Check the native six-plank order, its paid replacement and load-bearing refusal."""
import base64
import re
import sys
from pathlib import Path

from check import Reading, check_archive, check_package, digest, require
from rebuild import check_order, check_paused, world


def deck(entities, x=66, y=53):
    return at(entities, "Platform.IronTeeth", x, y, 15)


def at(entities, template, x, y, z):
    entry, = [e for e in entities.values() if e["Template"] == template and
              e["Components"]["BlockObject"]["Coordinates"] == {"X": x, "Y": y, "Z": z}]
    return entry


def check_deck(entity, finished):
    c = entity["Components"]
    require(c["BlockObject"]["Orientation"] == "Cw90", "Placement changed")
    goods = c.get("Inventory:ConstructionSite", {}).get("Storage", {}).get("Goods", [])
    require(goods == ([{"Good": "Plank", "Amount": 6}] if finished else []), "Wrong backing")
    require(c.get("BlockObjectState", {}).get("Finished", True) == finished and
            ("ConstructionSite" in c) != finished, "Wrong construction state")
    if not finished:
        require(c["ConstructionSite"]["BuildTimeProgressInHours"] == 0, "Expected unpaid order")


def check_refusal(folder, log, initial):
    require("PLATFORM refusal verified" in log and "indeterminate=False" in log and
            "wildfire_owned_player_rebuild original=" not in log, "Expected a safe refusal")
    state, loaded = world(folder / "loaded.timber")
    after, refused = world(folder / "refused.timber")
    require(deck(loaded) == initial, "Wrong support")
    at(loaded, "Path", 66, 53, 16)
    require(state == after and loaded == refused, "Refusal changed entities or fire state")
    print("Refusal preserved", len(loaded), "entities and the entire fire snapshot")


def check_completed(folder, log, entities, prior):
    require("PLATFORM completion verified" in log and "wildfire_owned_player_rebuild original=" not in log,
            "Missing restart")
    check_deck(deck(entities), True)
    next_save = folder / "reconciled.timber"
    _, after = world(next_save)
    read = Reading(next_save, 128)
    require(read.tick == prior.tick + 1, "Missed first step")
    for x, y in ((65, 53), (66, 53), (66, 54)):
        index = x + 128*y + 16384*15
        require(deck(entities, x, y) == deck(after, x, y), "Changed completed platform")
        require(prior.cells[index] & 15 == 0 and read.cells[index] & 15 == int((x, y) == (66, 53)),
                "Unexpected fuel after restart")
    print("First dispatch after reload", prior.tick, read.tick, "one fresh platform")


def check_deliveries(folder, pending, before, final):
    def stock(entity):
        backing = entity["Components"].get("Inventory:ConstructionSite", {})
        return sum(g["Amount"] for g in backing.get("Storage", {}).get("Goods", []) if g["Good"] == "Plank")

    for key, entity in before.items():
        if "ConstructionSite" in entity["Components"] and key in final and stock(entity) != stock(final[key]):
            print(entity["Template"], stock(entity), "to", stock(final[key]), "planks")
    supply = folder / "supply.timber"
    _, supplied = world(supply)
    site = deck(supplied)
    require(site["Id"] == pending["Id"] and 0 < stock(site) <= 6 and "ConstructionSite" in site["Components"],
            "Missing delivery to the unpaid site")
    require(Reading(supply, 128).cells[66 + 128*53 + 16384*15] & 15 == 0, "Unfinished site gained fuel")
    _, built = world(folder / "built.timber")
    require(deck(built)["Id"] == pending["Id"], "Different finished platform")
    check_deck(deck(built), True)


def check_surfaces(log, snapshots):
    rows = re.findall(r"^SURFACE (\w+) x=(\d+) y=(\d+) owner=([a-f0-9-]+) full=(\d+) cutaway=(\d+) charred=(True|False)",
                      log, re.M)
    require(len(rows) == 3*len(snapshots), "Missing platform view")
    for phase, (state, entities) in snapshots.items():
        burns = {line.split("\t")[1]: int(line.split("\t")[2])
                 for line in state["Snapshot"].splitlines() if line.startswith("BURN\t")}
        for x, y in ((65, 53), (66, 53), (66, 54)):
            owner = deck(entities, x, y)["Id"]
            key = base64.b64encode(f"structure:entity:{owner}".encode()).decode()
            charred = phase == "damaged" or (x, y) != (66, 53)
            require((burns.get(key, 0) > 0) == charred, "Damage record disagrees with expected appearance")
            matching = [r for r in rows if r[:4] == (phase, str(x), str(y), owner)]
            require(len(matching) == 1 and matching[0][-1] == str(charred) and
                    (phase == "ordered" and not charred or min(map(int, matching[0][4:6])) > 0),
                    "Missing wood, incorrect owner or stale damage")


def inspect(folder, log, opening, paid):
    check_package(folder, "SeasonObserver")
    current = world(opening)
    check_deck(deck(current[1]), True)
    shots = ["paid"] if paid else ["before", "site"]
    snapshots = {"paid" if paid else "damaged": current}
    if not paid:
        ordered = world(folder/"ordered.timber")
        check_deck(check_order(current, ordered, log), False)
        snapshots["ordered"] = current = ordered
    check_surfaces(log, snapshots)
    for shot in [*shots, "unselected"]:
        require((folder/f"{shot}.png").is_file(), "Missing platform screenshot")
    inspected = folder/"inspected.timber"
    require(world(inspected) == current, "Visual inspection changed settlement or damage")
    check_paused(Reading(opening, 128), Reading(inspected, 128))
    print("Platform appearance matched both models and damage records", *snapshots)


def audit(folder, source):
    check_archive(folder)
    mode = (folder / "platform").read_text()
    require(mode in ("start", "reload", "priority", "finished", "supported", "scorch", "scorch-finished"), "Unknown trial")
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Copy changed")
    log = (folder / "game.log").read_text()
    require("wildfire_owned_runtime_initialized origin=saved_world " in log and
            not re.search(r"SEASON failed|Shader error|^wildfire_\w+_failed |^\w+Exception:", log, re.M), "Native failure")
    opening = folder / "opening.timber"
    original, before = world(source)
    state, entities = world(opening)
    require(state == original and deck(before) == deck(entities), "Reload changed fire state or platform")
    if mode in ("scorch", "scorch-finished"):
        return inspect(folder, log, opening, mode == "scorch-finished")
    prior = Reading(opening, 128)
    if mode == "finished":
        source_clock = Reading(source, 128)
        print("Native clock drift on reload", prior.time - source_clock.time, "ticks")
        require(prior.time - source_clock.time in (-1, 0), "Unexpected native day change")
        return check_completed(folder, log, entities, prior)
    require(prior.day == 217 and prior.time == 217 * 768 and prior.tick == 982, "Wrong dawn")
    initial = deck(entities)
    check_deck(initial, mode in ("start", "supported"))
    if mode == "supported":
        return check_refusal(folder, log, initial)
    if mode == "start":
        order = folder / "ordered.timber"
        after = world(order)
        pending = check_order((state, entities), after, log)
        require(pending == deck(after[1]), "Wrong platform replaced")
        check_deck(pending, False)
        check_paused(prior, Reading(order, 128))
    else:
        pending = initial
        require("PLATFORM mill resumed" in log and "wildfire_owned_player_rebuild original=" not in log,
                "Expected the pending order and a restarted mill")
    observed, marker, _ = log.partition("SEASON finished day=218")
    require(marker, "Incomplete day")
    dispatches = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched game_update_id=\d+ tick=(\d+) ", observed, re.M)]
    end = Reading(folder / "end.timber", 128)
    require(end.time == prior.time + 768 and end.tick == 1443 and end.phase == 6_000_000 and
            dispatches == list(range(prior.tick + 1, end.tick + 1)), "Missing step or wrong calendar")
    _, final = world(folder / "end.timber")
    require(deck(final)["Id"] == pending["Id"], "Lost order")
    paid = mode == "priority"
    require(("PLATFORM priority=VeryHigh" in observed) == paid, "Unexpected builder priority")
    if paid:
        check_deliveries(folder, pending, entities, final)
    check_deck(deck(final), paid)
    for x, y in ((65, 53), (66, 53), (66, 54)):
        index = x + 128*y + 16384*15
        require(prior.cells[index] & 15 == 0, "Expected exhausted platforms")
        if (x, y) == (66, 53):
            require(end.cells[index] & 15 == int(paid), "Unexpected replacement fuel")
        else:
            require(deck(entities, x, y) == deck(final, x, y) and end.cells[index] & 15 == 0, "Neighbor changed")
    print(mode, len(dispatches), "fire steps", "paid" if paid else "waiting", end.date)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
