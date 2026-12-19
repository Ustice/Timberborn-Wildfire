"""Follow one unit of ash from an industrial fire to a growing Folktails carrot."""
from pathlib import Path
from typing import NamedTuple
import re
import sys

from ash import field
from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed
from deck import at
from factory import read_world
from shaft import audit as audit_shaft, reopen
from warehouse import audit as audit_cooling, check_restart
from warehouse_bell import building_damage


SITE = 81, 52, 5
CELL = SITE[0] + 128 * (SITE[1] + 128 * SITE[2])
SATCHEL = "Inventory:Wildfire.FertilizerSatchel"
OUTPUT = "Inventory:Wildfire.FertileAshOutput"


class Crop(NamedTuple):
    plant: str
    growth: float
    farmers: tuple[str, ...]
    flags: int
    inbound: int


def check_farmer(entities, worker, amount):
    job = worker["Wildfire.FertilizerJob"]
    require(amount == 1 and job["OrderCell"] == CELL, "Wrong fertilizer or destination")
    employer = entities[worker["Worker"]["Workplace"]]
    require(employer["Template"] == "EfficientFarmHouse.Folktails", "Expected a farmer")
    source, inventory = job["Source"].split(":", 1)
    flag = entities[source]
    require(flag["Template"] == "GathererFlag.Folktails" and "Inventory:" + inventory == OUTPUT,
            "Expected a direct pickup from a gathering flag")
    goods = flag["Components"][OUTPUT]["Storage"]["Goods"]
    require(goods == [{"Good": "FertileAsh", "Amount": 19}], "Expected one withdrawal from a full flag")


def supplies(entities):
    bags = []
    flags = inbound = 0
    for key, entity in entities.items():
        c = entity["Components"]
        held = c.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if held.get("Good") == "FertileAsh":
            inbound += held["Amount"]
        for name, inventory in c.items():
            if not name.startswith("Inventory:"):
                continue
            amount = sum(item["Amount"] for item in inventory.get("Storage", {}).get("Goods", [])
                         if item["Good"] == "FertileAsh")
            if not amount:
                continue
            if name == SATCHEL:
                check_farmer(entities, c, amount)
                bags.append(key)
            else:
                require(name == OUTPUT and entity["Template"] == "GathererFlag.Folktails",
                        "Unexpected supply outside the gathering flags")
                flags += amount
    return flags, tuple(bags), inbound


def sample(path, *, ordered=False, carried=False, treated=False):
    pending = ordered or carried
    reading = Reading(path, 128)
    world = read_world(path)
    entities = {e["Id"]: e for e in world["Entities"]}
    orders = world["Singletons"]["WildfireFertilizeDesignations"]
    require(orders.get("Maintained", "") == (str(CELL) if pending or treated else "") and
            not orders["CropDesignations"] and not orders["ForestryDesignations"],
            f"Wrong orders at {path.stem}")
    carrot = at(entities, "Carrot", *SITE)
    growth = carrot["Components"]["Growable"]["GrowthProgress"]
    require(0 < growth < 1 and (reading.air[CELL] >> 9 & 63) == int(treated), "Wrong plant or soil")
    flags, bags, inbound = supplies(entities)
    require(len(bags) == int(carried), f"Unexpected cargo at {path.stem}")
    loose = field(reading)
    require(loose + flags + len(bags) + inbound == 1413, f"Lost or duplicated ash at {path.stem}")
    print(path.stem, reading.tick, "soil, flags, bags, incoming", loose, flags, len(bags), inbound,
          "carrot", growth)
    return Crop(carrot["Id"], growth, bags, flags, inbound)


def audit(folder, source):
    mode = (folder/"shaft").read_text()
    restart = mode == "carrot-resume"
    mark = mode != "carrot-control"
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Input changed")
    require(digest(source.parent/"player-package.json") == digest(folder/"player-package.json"), "Package changed")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=456\n" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete farm day")
    opened = Reading(folder/"opening.timber", 128)
    end = Reading(folder/"end.timber", 128)
    require(opened.day == 455 and end.time == 456*768 and opened.seed == end.seed, "Unexpected clock")
    check_elapsed(opened, end, observed_steps(folder, log))
    require(building_damage(read_world(source)) == building_damage(read_world(end.path)), "Damage shifted")
    original = sample(source, carried=restart)
    require(sample(opened.path, carried=restart) == original, "Changed crop, cargo or stock on load")
    if restart:
        check_restart(read_world(source), read_world(opened.path))
    else:
        reopen(folder, source)
        require(sample(folder/"plot.timber", ordered=mark).plant == original.plant, "Brush changed crop")
        require(log.count("wildfire_fertilize_tool_applied cell_count=1 remove=false total_fertilize_designations=1")
                == int(mark), "Missing or repeated brush order")
        if mark:
            require(sample(folder/"satchel.timber", carried=True).plant == original.plant, "Pickup changed crop")
    if mark:
        require(sample(folder/"applied.timber", treated=True).plant == original.plant, "Application changed crop")
    result = sample(end.path, treated=mark)
    require(result.plant == original.plant and result.growth > original.growth, "Changed crop or stalled growth")
    require(flag_units(end.path) == [20, 20], "Gatherers did not refill the flags by dawn")
    return result.growth


def flag_units(path):
    entities = {e["Id"]: e for e in read_world(path)["Entities"]}
    units = []
    for x in (68, 69):
        flag = at(entities, "GathererFlag.Folktails", x, 68, 5)["Components"]
        require(not flag.get("GatherablePrioritizer", {}).get("PrioritizedGatherable"), "Changed flag priority")
        goods = flag.get(OUTPUT, {}).get("Storage", {}).get("Goods", [])
        units.append(sum(g["Amount"] for g in goods if g["Good"] == "FertileAsh"))
    return units


def check_recovery(fire, cooled, built):
    check_archive(fire)
    require((fire/"factory-day").read_text() == "paper-dry", "Expected the dry warehouse fire")
    require(len({digest(f/"player-package.json") for f in (fire, cooled, built)}) == 1, "Mixed recovery builds")
    audit_cooling(cooled, fire/"end.timber")
    audit_shaft(built, cooled/"end.timber")
    require(flag_units(fire/"end.timber") == [0, 0] and flag_units(cooled/"end.timber") == [12, 14] and
            flag_units(built/"end.timber") == [20, 20], "Expected ordinary ash collection through reconstruction")
    # Removing the upper shaft also removes its ash landing surface. Its
    # single unit falls onto a stronger deposit below. Deposits merge by max.
    upper = 96 + 128 * (62 + 128 * 6)
    lower = upper - 128*128
    start = Reading(cooled/"end.timber", 128)
    end = Reading(built/"end.timber", 128)
    require([(r.air[upper] >> 9 & 7, r.air[lower] >> 9 & 7) for r in (start, end)] == [(1, 2), (0, 2)] and
            field(start) - field(end) == 15, "Expected fourteen pickups and one merged deposit")


def compare(fire, cooled, built, marked, control, resumed):
    check_recovery(fire, cooled, built)
    source = built/"end.timber"
    trials = marked, control, resumed
    require([(f/"shaft").read_text() for f in trials] == ["carrot", "carrot-control", "carrot-resume"],
            "Expected a marked plot, control and satchel reload")
    treated = audit(marked, source)
    untreated = audit(control, source)
    restarted = audit(resumed, marked/"satchel.timber")
    # The native planting schedule elsewhere can differ after reloading.
    # Compare the application clock, the selected crop and the entire air
    # plane (including all ash grades), independently of distant plantings.
    def application(folder):
        path = folder/"applied.timber"
        r = Reading(path, 128)
        entities = {e["Id"]: e for e in read_world(path)["Entities"]}
        plant = at(entities, "Carrot", *SITE)
        return r.tick, r.time, r.phase, plant["Components"]["Growable"], r.cells[CELL], r.air

    require(application(marked) == application(resumed), "Application changed on reload")
    start = sample(source).growth
    require(untreated < min(treated, restarted), "Recovered ash did not improve growth")
    require(treated == restarted, "Carrot growth changed after loading the satchel")
    print("Day 455 growth in percentage points")
    for name, final in zip(("marked", "control", "reloaded"), (treated, untreated, restarted)):
        print(name, round(100 * (final - start), 4))


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
