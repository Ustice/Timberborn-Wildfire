"""Follow a marked kohlrabi and an untreated control through the same farm days."""
import json
import re
import sys
import zipfile
from dataclasses import asdict
from pathlib import Path

from ash import field, stock
from check import Reading, check_archive, digest, require
from deck import at, world
from food import audit_food, field_map
from smoke_route import audit_routes, audit_walk

CELL = 268867
UNIT = {"Good": "FertileAsh", "Amount": 1}
SATCHEL = "Inventory:Wildfire.FertilizerSatchel"


def sample(file):
    state, entities = world(file)
    plant = at(entities, "Kohlrabi", 67, 52, 16)
    reading = Reading(file, 128)
    with zipfile.ZipFile(file) as archive:
        orders = json.loads(archive.read("world.json"))["Singletons"]["WildfireFertilizeDesignations"]
    cargo = []
    for entity in entities.values():
        goods = entity["Components"].get(SATCHEL, {}).get("Storage", {}).get("Goods", [])
        if goods:
            require(goods == [UNIT], "Unexpected satchel")
            cargo.append(entity)
    ash = (reading.air[CELL] >> 9) & 7
    require((reading.air[CELL] >> 12) & 7 == 0, "Tainted site")
    growth = plant["Components"]["Growable"]["GrowthProgress"]
    quantities = stock(entities), len(cargo), ash
    print(file.stem, reading.tick, "flag, satchel, soil", quantities, "field", field(reading), "growth", growth)
    # The flag keeps gathering on other cells. Include the whole field and ash in transit.
    inbound = sum(e["Components"].get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount") == UNIT
                  for e in entities.values())
    require(field(reading) + stock(entities) + len(cargo) + inbound == 41, "Lost or duplicated ash")
    marks = orders.get("Maintained", "")
    legacy = orders["CropDesignations"]
    require(not (marks and legacy) and not orders["ForestryDesignations"], "Unexpected mixed farm orders")
    return state, plant, reading, quantities, marks or legacy, cargo


def check_restart(folder, source, log, cancelled):
    require("CROP restart observed" in log, "Missing restart")
    original, plant, _, _, _, cargo = sample(source)
    reloaded, target, start, held, request, saved = sample(folder / "opening.timber")
    require(original == reloaded and target == plant and held == (0, 1, 0) and request == str(CELL), "Changed order")
    require(cargo[0]["Id"] == saved[0]["Id"], "Cargo owner changed")
    for key in (SATCHEL, "Wildfire.FertilizerJob", "Worker"):
        require(cargo[0]["Components"][key] == saved[0]["Components"][key], "Changed " + key)
    _, result, end, after, request, _ = sample(folder / "result.timber")
    require(result["Id"] == plant["Id"] and start.tick < end.tick <= start.tick + 97, "Unexpected restart window")
    if cancelled:
        require(not request and after == (0, 1, 0) and end.tick >= start.tick + 96, "Cancelled cargo changed")
        require(field(start) == field(end), "Cancelled application altered the field")
    else:
        # crop.ts pins the pre-maintenance satchel and crossing saves.
        require(not request and after == (0, 0, 1), "Legacy order did not complete after restart")


def check_day(folder, source):
    check_archive(folder)
    mode = (folder / "crop").read_text()
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    food = mode in ("food", "food-control")
    follow = food or mode in ("harvest", "harvest-control")
    finish = 223 if food else 222 if follow else 220
    observed, marker, _ = log.partition(f"SEASON finished day={finish}")
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    if mode == "brush":
        require(not marker and "SEASON erased day=219 fraction=0 " in log, "Clock advanced")
        require("BRUSH ripe plot marked and erased" in log and "wildfire_fertilize_tool_failed" not in log,
                "Missing ripe cancellation or failed callback")
        require(re.findall(r"^wildfire_fertilize_tool_applied cell_count=(\d+)", log, re.M) == ["3", "3"],
                "Wrong new order count or duplicate notification")
        original, plants = world(source)
        for tag, orders in (("painted", f"{CELL},{CELL+1},{CELL+129}"), ("again", f"{CELL},{CELL+1},{CELL+129}"), ("erased", "")):
            state, plant, _, stock, pending, _ = sample(folder/(tag+".timber"))
            require(state == original and pending == orders and stock == (1, 0, 0) and
                    plant == at(plants, "Kohlrabi", 67, 52, 16), "Brush changed the field, plant, cargo or orders")
        print("Three unique marks including a ripe crop, zero duplicate marks and three cancellations")
        return
    if mode == "route":
        require(not marker and "SEASON after-route day=219 fraction=0" in log, "Clock advanced")
        return audit_routes(folder, log)
    if mode in ("resume", "drift-resume"):
        _, plant, start, held, order, carrier = sample(source)
        require(held == (0, 1, 0) and order == str(CELL), "Missing marked cargo")
        for name in ("opening", "satchel"):
            _, same, saved, stock, pending, workers = sample(folder/(name+".timber"))
            require(saved.tick == start.tick and pending == order and held == stock and plant == same and
                    carrier[0]["Id"] == workers[0]["Id"], "Changed worker, plant or cargo")
        _, same, end, held, order, _ = sample(folder/"applied.timber")
        require(end.tick > start.tick and plant["Id"] == same["Id"] and held == (0, 0, 1) and not order and
                field(end) == field(start) + 1, "Missing or duplicate delivery")
        return audit_walk(folder, log, mode)
    if mode in ("restart", "cancel"):
        return check_restart(folder, source, log, mode == "cancel")
    delivery = mode in ("delivery", "light", "drift", "sweep", "barrier", "detour")
    require(delivery or marker and (follow or mode in ("mark", "control")), "Incomplete trial")
    first, origin, start, counts, request, _ = sample(folder / "opening.timber")
    require(first == world(source)[0] and start.time == 219*768 and start.tick == 1904 and
            counts == (1, 0, 0) and not request, "Wrong origin")
    state, selected, _, held, request, _ = sample(folder / "selected.timber")
    marked = delivery or mode in ("mark", "harvest", "food")
    require(origin == selected and state == first and held == counts and
            request == (str(CELL) if marked else ""), "Designation changed plant, stock or field")
    if marked:
        _, plant, pickup, held, request, cargo = sample(folder / "satchel.timber")
        require(plant["Id"] == origin["Id"] and request == str(CELL) and held == (0, 1, 0), "Wrong pickup")
        _, people = world(folder / "satchel.timber")
        c = cargo[0]["Components"]
        flag = at(people, "GathererFlag.IronTeeth", 59, 65, 16)
        require(people[c["Worker"]["Workplace"]]["Template"] == "FarmHouse.IronTeeth" and
                c["Wildfire.FertilizerJob"]["Source"] == flag["Id"] + ":Wildfire.FertileAshOutput", "Wrong source or workplace")
        _, plant, applied, held, request, _ = sample(folder / "applied.timber")
        require(plant["Id"] == origin["Id"] and request == str(CELL) and held == (0, 0, 1), "Wrong application")
        require(applied.tick > pickup.tick and field(applied) == field(pickup) + 1, "Wrong field change")
        if delivery:
            _, original, crossing, at_crossing, request, loaded = sample(folder / "crossing.timber")
            require(original["Id"] == plant["Id"] and request == str(CELL) and at_crossing == (0, 1, 0)
                    and loaded[0]["Id"] == cargo[0]["Id"], "Wrong delivery at crossing")
            require(pickup.tick < crossing.tick < applied.tick, "Unexpected timing")
            if mode == "barrier":
                _, _, closed, held, order, workers = sample(folder / "blocked.timber")
                require(closed.tick == start.tick + 10 and held == (0, 1, 0) and order == str(CELL)
                        and workers[0]["Id"] == cargo[0]["Id"], "Lost job or cargo during closure")
                farm = at(people, "FarmHouse.IronTeeth", 62, 71, 16)
                require(c["Worker"]["Workplace"] == farm["Id"], "Wrong farmhouse")
                require(crossing.tick > start.tick + 14 and "FARM_PLAN 8 blocked " in log, "No blocked plan")
            return audit_walk(folder, log, mode)
    _, plant, end, held, request, _ = sample(folder / ("day-220.timber" if follow else "end.timber"))
    require(plant["Id"] == origin["Id"] and request == (str(CELL) if marked else "") and held[1:] == (0, int(marked)), "Wrong finish")
    require(end.time == start.time + 768 and end.tick == 2365 and end.phase == 2_000_000, "Wrong day length")
    if follow:
        end = harvest(folder, origin, marked, finish)
    steps = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched game_update_id=\d+ tick=(\d+) ", observed, re.M)]
    require(steps == list(range(start.tick + 1, end.tick + 1)), "Fire step gap")
    if food:
        require(digest(source) == "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6",
                "Different day 219 source")
        return audit_food(folder)


def harvest(folder, origin, marked, finish):
    key = origin["Id"]
    _, before, dawn, held, request, _ = sample(folder / "day-221.timber")
    require(before["Id"] == key and request == (str(CELL) if marked else "") and held[1:] == (0, int(marked)), "Unexpected second dawn")
    ripe, end = [Reading(folder / (tag + ".timber"), 128) for tag in ("ripe", "end")]
    require(dawn.time <= ripe.time < end.time == finish * 768, "Unexpected crop sequence")
    _, plants = world(folder / "ripe.timber")
    plant = at(plants, "Kohlrabi", 67, 52, 16)
    require(plant["Id"] == key and "Growable" not in plant["Components"] and
            "LivingNaturalResource" not in plant["Components"], "Original plant did not mature")
    _, plants = world(folder / "end.timber")
    removed = folder / "removed.timber"
    print("Day 221 native ticks to maturity", ripe.time - dawn.time, "soil ash at dawn", (end.air[CELL] >> 9) & 7)
    if key in plants:
        require(not removed.exists() and plants[key] == plant, "Ripe plant changed without removal")
        print("Still standing at dawn", end.time - ripe.time, "ticks after maturity")
    else:
        require(removed.exists() and key not in world(removed)[1], "Missing removal observation")
        removal = Reading(removed, 128)
        require(ripe.time < removal.time <= end.time, "Unexpected removal time")
        print("Removed after", removal.time - ripe.time, "ticks")
    if marked:
        for file in (ripe.path, end.path, *([removed] if removed.exists() else [])):
            with zipfile.ZipFile(file) as archive:
                marks = json.loads(archive.read("world.json"))["Singletons"]["WildfireFertilizeDesignations"]
            require(marks["Maintained"] == str(CELL) and (Reading(file, 128).air[CELL] >> 9 & 63) == 1,
                    "Lost mark or worked ash across harvest")
    return end


def compare(marked, control):
    modes = (marked / "crop").read_text(), (control / "crop").read_text()
    food = modes == ("food", "food-control")
    follow = food or modes == ("harvest", "harvest-control")
    require(follow or modes == ("mark", "control"),
            "Expected paired marked and control trials")
    for folder in (marked, control):
        check_archive(folder)
    require(world(marked / "opening.timber")[0] == world(control / "opening.timber")[0], "Different opening fields")

    checkpoint = "day-220.timber" if follow else "end.timber"

    def growing(folder):
        _, entities = world(folder / checkpoint)
        return {key: e["Components"]["Growable"]["GrowthProgress"] for key, e in entities.items()
                if e["Template"] == "Kohlrabi" and "Growable" in e["Components"]}

    treated, untreated = growing(marked), growing(control)
    shared = treated.keys() & untreated.keys()
    key = at(world(marked / "opening.timber")[1], "Kohlrabi", 67, 52, 16)["Id"]
    require(len(shared) > 1 and {i for i in shared if treated[i] != untreated[i]} == {key},
            "Expected only the designated plant to differ among matching identities")
    require(treated[key] > untreated[key], "No growth benefit")
    a, b = (Reading(folder / checkpoint, 128) for folder in (marked, control))
    require([i for i, (x, y) in enumerate(zip(a.air, b.air, strict=True)) if x != y] == [CELL],
            "Different transport outside the marked cell")
    print(len(shared), "matching growing plants, one difference", 100 * (treated[key] - untreated[key]), "points")

    if follow:
        compare_harvest(marked, control, key)
    if food:
        for binary in ("Wildfire.Core.dll", "Wildfire.Timberborn.dll"):
            require(digest(marked/"probe"/"Scripts"/binary) == digest(control/"probe"/"Scripts"/binary),
                    "Different builds of " + binary)
        results = {}
        for folder in (marked, control):
            days = check_day(folder, folder/"copy"/(folder.name+".timber"))
            results[(folder/"crop").read_text()] = dict(days=[asdict(row) for row in days], plots=field_map(folder))
        print(json.dumps(results, separators=(",", ":")))


def compare_harvest(marked, control, key):
    def identity(folder):
        return digest(folder/"copy"/(folder.name+".timber")), digest(folder/"probe/ComputeShaders/wildfire_compute_mac")

    require(identity(marked) == identity(control), "Different starting copy or compute bundle")
    for tag in ("day-221", "end"):
        first, second = [Reading(folder / (tag+".timber"), 128) for folder in (marked, control)]
        require((first.tick, first.phase, first.time) == (second.tick, second.phase, second.time),
                "Mismatched dawns")
        plants = [world(folder / (tag+".timber"))[1] for folder in (marked, control)]
        if tag == "day-221":
            growth = [p[key]["Components"]["Growable"]["GrowthProgress"] for p in plants]
            print("Second dawn progress", growth)
        else:
            print("Original still standing at final dawn", [key in p for p in plants])
    ripe = [Reading(folder / "ripe.timber", 128).time - 221*768 for folder in (marked, control)]
    print("Day 221 maturity", ripe, "observed lead in native ticks", ripe[1] - ripe[0])


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        check_day(*map(Path, sys.argv[1:]))
