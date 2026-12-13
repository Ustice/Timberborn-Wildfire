"""Check the native six-plank order, its paid replacement and load-bearing refusal."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, require


def world(file):
    with zipfile.ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = {e["Id"]: e for e in data["Entities"]}
    require(len(entities) == len(data["Entities"]), "Duplicate entity")
    return data["Singletons"]["WildfireRuntime"], entities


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


def audit(folder, source):
    check_archive(folder)
    mode = (folder / "platform").read_text()
    require(mode in ("start", "reload", "priority", "finished", "supported"), "Unknown trial")
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Copy changed")
    log = (folder / "game.log").read_text()
    require("wildfire_owned_runtime_initialized origin=saved_world " in log and
            not re.search(r"SEASON failed|Shader error|^wildfire_\w+_failed |^\w+Exception:", log, re.M), "Native failure")
    opening = folder / "opening.timber"
    original, before = world(source)
    state, entities = world(opening)
    require(state == original and deck(before) == deck(entities), "Reload changed fire state or platform")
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
        _, changed = world(order)
        pending = deck(changed)
        check_deck(pending, False)
        old, new = initial["Id"], pending["Id"]
        require(f"wildfire_owned_player_rebuild original={old} replacement={new} full_cost=True" in log,
                "Wrong native replacement")
        require(entities.keys() - changed.keys() == {old} and changed.keys() - entities.keys() == {new}
                and all(entities[k] == changed[k] for k in entities.keys() & changed.keys()), "Unrelated mutation or refund")
        paused = Reading(order, 128)
        require((prior.tick, prior.phase, prior.time, prior.cells, prior.air) ==
                (paused.tick, paused.phase, paused.time, paused.cells, paused.air), "Paused field changed")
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
