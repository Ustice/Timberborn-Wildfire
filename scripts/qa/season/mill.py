"""Audit full-price replacement in a damaged wood district, including a mid-build reload."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed
from deck import at
from factory import read_world
from rebuild import check_order, check_paused, world
from warehouse import check_restart
from warehouse_bell import building_damage


def settings(entity):
    c = entity["Components"]
    return (c["BlockObject"], c["Manufactory"].get("CurrentRecipe"),
            c["Workplace"]["DesiredWorkers"], c["WorkplaceWorkerType"]["WorkerType"],
            c.get("Wildfire.FireBrigadeWorkplace"), c.get("WorkplacePriority"),
            c.get("HaulPrioritizable"), c.get("PausableBuilding"))


def stock(entity, inventory="ConstructionSite"):
    goods = entity["Components"].get("Inventory:" + inventory, {}).get("Storage", {}).get("Goods", [])
    amounts = {g["Good"]: g["Amount"] for g in goods}
    require(len(amounts) == len(goods), "Duplicate inventory entry")
    return amounts


def check_payment(cost, previous, current):
    require(current.keys() <= cost.keys() and all(
        previous.get(k, 0) <= current.get(k, 0) <= limit for k, limit in cost.items()),
        "Construction payment lost, substituted or exceeded its cost")


def first_dawn(progress, original, paid):
    deposited = stock(progress)
    cost = stock(original)
    check_payment(cost, paid, deposited)
    require(settings(progress) == settings(original), "Press orders changed before dawn")
    work = progress["Components"].get("ConstructionSite", {})
    require(work.get("BuildTimeProgressInHours", 0) > 0 and
            sum(paid.values()) < sum(deposited.values()) < sum(cost.values()),
            "Expected active construction at the distant press")
    print("Press under construction. Continue with press-resume.", deposited)


def order(folder, log, before, opened, old):
    ordered = folder/"ordered.timber"
    site = check_order(before, world(ordered), log)
    check_paused(opened, Reading(ordered, 128))
    require(old["Components"]["Manufactory"]["IngredientsConsumed"], "Expected an interrupted batch")
    require(site["Template"] == old["Template"] and settings(site) == settings(old), "Changed orders")
    machine = site["Components"]["Manufactory"]
    require(not machine["IngredientsConsumed"] and machine["ProductionProgress"] == 0, "Inherited batch")
    return site


def audit(folder, source):
    check_archive(folder)
    mode = (folder/"mill").read_text()
    press = mode.startswith("press")
    resume = mode.endswith("-resume")
    recipe = "Book" if press else "Paper"
    template, x, y = ("PrintingPress.Folktails", 97, 73) if press else ("PaperMill.Folktails", 84, 63)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong colony")
    log = (folder/"game.log").read_text()
    opened = Reading(folder/"opening.timber", 128)
    end = Reading(folder/"end.timber", 128)
    require(f"SEASON finished day={end.day}\n" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete or failed recovery")
    long_build = press and resume
    require(opened.day == (457 if long_build else 456) and opened.seed == end.seed, "Wrong day or seed")
    require(end.time == end.day*768 and opened.day < end.day <= (461 if long_build else 457), "Wrong dawn")
    check_restart(read_world(source), read_world(opened.path))
    check_elapsed(opened, end, observed_steps(folder, log))
    damage = building_damage(read_world(opened.path))
    before = world(opened.path)
    old = at(before[1], template, x, y, 5)
    if resume:
        parent = source.parent
        if press:
            first = parent/"copy"/(parent.name+".timber")
            audit(parent, first)
        require(digest(folder/"player-package.json") == digest(parent/"player-package.json"), "Mixed packages")
        require(old == world(source)[1][old["Id"]], "Changed construction on reload")
        site = old
    else:
        parent = folder
        del damage["structure:entity:" + old["Id"]]
        site = order(folder, log, before, opened, old)
    original = at(world(parent/"opening.timber")[1], template, x, y, 5)
    cost = stock(original)
    partial = world(parent/"delivery.timber")[1][site["Id"]]
    paid = stock(partial)
    check_payment(cost, {}, paid)
    require(0 < sum(paid.values()) < sum(cost.values()), "Expected a partial delivery")
    require(settings(partial) == settings(original), "Changed settings during construction")
    parent_log = (parent/"game.log").read_text()
    links = re.search(rf"^MILL before recipe={recipe} progress=[^ ]+ links=(.*)$", parent_log, re.M)
    require(links and links[1], "Missing original power connections")
    if press and not resume:
        require(building_damage(read_world(end.path)) == damage, "Unrelated damage changed")
        first_dawn(world(end.path)[1][site["Id"]], original, paid)
        return
    if long_build:
        previous = stock(site)
        for day in range(opened.day+1, end.day):
            dawn = folder/f"day-{day}.timber"
            current = world(dawn)[1][site["Id"]]
            require(settings(current) == settings(original), "Press lost orders during construction")
            check_payment(cost, previous, stock(current))
            require(building_damage(read_world(dawn)) == damage, "Damage shifted during construction")
            previous = stock(current)
            print("Day", day, previous)
    after = re.search(rf"^MILL built recipe={recipe} progress=[^ ]+ links=(.*)$", log, re.M)
    require(after and after[1] == links[1], "Lost recipe or power connection")
    for name in ("built", "end"):
        save = folder/(name+".timber")
        entities = world(save)[1]
        replacement = entities[site["Id"]]
        require("ConstructionSite" not in replacement["Components"] and stock(replacement) == cost,
                "Missing construction payment")
        require(settings(replacement) == settings(original), "Lost settings")
        require(building_damage(read_world(save)) == damage, "Unrelated damage changed")
    if press:
        workers = sum(e["Components"].get("Worker", {}).get("Workplace") == site["Id"] for e in entities.values())
        require(workers == 2 and stock(replacement, "Manufactory").get("Paper", 0) > 0,
                "The completed press did not receive labor and paper")
    else:
        require(stock(replacement, "Manufactory").get("Paper", 0) > 0, "No fresh paper by dawn")
    print(template, "paid", cost, "links", len(links[1].split(",")), "remaining damage records", len(damage))


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
