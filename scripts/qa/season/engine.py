"""Trace one paid geothermal rebuild and the press it supplies, across a reload."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, check_player, digest, observed_steps, require
from cooling import check_elapsed
from deck import at
from factory import read_world
from mill import check_payment, settings
from rebuild import check_order, check_paused, world
from saved_stock import stock
from warehouse import check_restart
from warehouse_bell import building_damage


def engine(entities):
    return at(entities, "GeothermalEngine.Folktails", 98, 70, 5)


def press(entities):
    return at(entities, "PrintingPress.Folktails", 97, 73, 5)


def fields(entities):
    return {key: e for key, e in entities.items() if e["Template"] == "GeothermalField"}


def wire_trial(folder, log, opened):
    check_player(folder)
    before = world(opened.path)
    original = engine(before[1])
    station = at(before[1], "WeatherStation.Folktails", 37, 112, 14)
    require(station["Components"]["Automator"]["State"] == "Off", "Expected an inactive signal")
    require(f"wildfire_owned_player_rebuild_rejected original={original['Id']} indeterminate=False" in log
            and "SEASON failed" not in log, "Missing safe refusal")
    wired = world(folder/"wired.timber")
    wire = engine(wired[1])["Components"].pop("Automatable")
    require(wire == {"Input": station["Id"]} and wired == before, "Wiring changed unrelated state")
    require(world(folder/"disconnected.timber") == before, "Disconnect failed to restore the original state")
    ordered = folder/"ordered.timber"
    check_paused(opened, Reading(ordered, 128))
    require(check_order(before, world(ordered), log)["Template"] == original["Template"], "Wrong order")
    print("Inactive weather signal blocked replacement. Disconnect restored the order.")


def audit(folder, source):
    check_archive(folder)
    resume = (folder/"mill").read_text() == "engine-resume"
    parent = source.parent if resume else folder
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong colony")
    if resume:
        audit(parent, parent/"copy"/(parent.name+".timber"))
        require(digest(folder/"player-package.json") == digest(parent/"player-package.json"), "Mixed packages")
    log = (folder/"game.log").read_text()
    opened = Reading(folder/"opening.timber", 128)
    check_restart(read_world(source), read_world(opened.path))
    if (folder/"mill").read_text() == "engine-wire":
        return wire_trial(folder, log, opened)
    end = Reading(folder/"end.timber", 128)
    require(f"SEASON finished day={end.day}\n" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Failed recovery")
    require(opened.day == (460 if resume else 459) and opened.seed == end.seed and
            end.time == end.day*768 and opened.day < end.day <= (464 if resume else 460), "Wrong dawn")
    check_elapsed(opened, end, observed_steps(folder, log))
    before = world(parent/"opening.timber")
    old = engine(before[1])
    consumer = press(before[1])
    field = at(before[1], "GeothermalField", 98, 70, 5)
    cost = stock(old)
    require(cost == {"Log": 50, "Plank": 30} and stock(consumer, "Manufactory") == {"Paper": 12}
            and consumer["Components"]["Manufactory"]["CurrentRecipe"] == "Book",
            "Expected a stocked idle Book press and the paid engine")
    damage = building_damage(read_world(parent/"opening.timber"))
    del damage["structure:entity:" + old["Id"]]
    ordered = parent/"ordered.timber"
    initial = (parent/"game.log").read_text()
    site = check_order(before, world(ordered), initial)
    check_paused(Reading(parent/"opening.timber", 128), Reading(ordered, 128))
    require(engine(world(ordered)[1]) == site, "Replaced a different building")
    links = re.search(r"^ENGINE before output=0 shared=True books=0 links=(.+)$", initial, re.M)
    require(links, "Engine was not on the idle press network")
    if resume:
        require(engine(world(source)[1]) == engine(world(opened.path)[1]), "Reload changed payment or work")
    previous = {}
    saves = [parent/"delivery.timber"]
    if resume:
        saves.extend([source, opened.path])
        saves.extend(folder/f"day-{day}.timber" for day in range(opened.day+1, end.day))
    saves.extend(folder/f"{name}.timber" for name in ("built", "printed") if (folder/f"{name}.timber").exists())
    for save in [*saves, end.path]:
        entities = world(save)[1]
        current = engine(entities)
        require(current["Id"] == site["Id"] and current["Components"]["BlockObject"] == old["Components"]["BlockObject"],
                "Wrong engine or placement")
        require(fields(entities) == fields(before[1]) and entities[field["Id"]] == field, "Field changed")
        require(building_damage(read_world(save)) == damage, "Unrelated damage changed")
        require(press(entities)["Id"] == consumer["Id"] and settings(press(entities)) == settings(consumer),
                "Rebuilt press lost orders")
        paid = stock(current)
        check_payment(cost, previous, paid)
        previous = paid
        if save == saves[0]:
            require(0 < sum(paid.values()) < sum(cost.values()), "Expected a partial delivery")
        if save.stem == "built":
            require(paid == cost and "ConstructionSite" not in current["Components"], "Premature completion")
            require(stock(press(entities), "Manufactory") == {"Paper": 12}, "Press operated before power returned")
        if save.stem == "printed":
            goods = stock(press(entities), "Manufactory")
            require(goods.get("Book", 0) > 0 and goods.get("Paper", 0) < 12, "Expected paper converted into a book")
        print(save.stem, paid)
    if not resume and "ConstructionSite" in current["Components"]:
        print("Continue with engine-resume")
        return
    require(paid == cost and "ConstructionSite" not in current["Components"], "Incomplete engine")
    after = re.search(r"^ENGINE printed output=400 shared=True books=[1-9]\d* links=(.+)$", log, re.M)
    require(after and after[1] == links[1] and (folder/"built.timber").is_file() and (folder/"printed.timber").is_file(),
            "Expected 400 hp, restored connections and a new book")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
