"""Follow one unit of ash from an industrial fire to a growing Folktails carrot."""
from itertools import groupby
from pathlib import Path
from typing import NamedTuple
import re
import sys

from ash import field
from check import Reading, check_archive, check_package, digest, observed_steps, require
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


class Ash(NamedTuple):
    ground: int
    flags: tuple[int, ...]
    farmers: tuple[str, ...]
    inbound: int

    @property
    def total(self):
        # check_farmer verifies that each loaded satchel holds exactly one unit.
        return self.ground + sum(self.flags) + len(self.farmers) + self.inbound

    def check_balance(self, original, stage):
        require(self.total == original.total,
                f"Lost or duplicated ash at {stage}: {original.total} -> {self.total}")


class Crop(NamedTuple):
    plant: str
    growth: float
    ash: Ash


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


def ledger(reading, entities):
    require(not any((v >> 9) & 7 and (v >> 12) & 7 for v in reading.air), "Unexpected tainted deposit")
    flags, bags, inbound = supplies(entities)
    units = flag_units(entities)
    require(sum(units) == flags, "Ash stored outside the two test flags")
    require(all(0 <= count <= 20 for count in units), "Invalid flag stock")
    return Ash(field(reading), units, bags, inbound)


def check_flags(log, opening, after_pickup):
    transitions = {68: [], 69: []}
    for line in log.splitlines():
        if not line.startswith("FARM_FLAG "):
            continue
        match = re.fullmatch(r"FARM_FLAG x=(68|69) stock=(19|20) work=(True|False) warning=False", line)
        require(match, f"Unexpected gathering status: {line}")
        x, stock, work = match.groups()
        transitions[int(x)].append((int(stock), work == "True"))
    for x, initial, paid in zip((68, 69), opening, after_pickup, strict=True):
        states = transitions[x]
        require((20, True) in states and (20, False) in states and states[-1][0] == 20,
                f"Missing full flag across shift change at {x}")
        amounts = [value for value, _ in groupby(stock for stock, _ in states)]
        expected = [value for value, _ in groupby((initial, paid, 20))]
        require(amounts == expected, f"Unexpected withdrawal or refill at {x}: {amounts}")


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
    ash = ledger(reading, entities)
    require(len(ash.farmers) == int(carried), f"Unexpected cargo at {path.stem}")
    print(path.stem, reading.tick, "soil, flags, bags, incoming", ash.ground, ash.flags,
          len(ash.farmers), ash.inbound, "carrot", growth)
    return Crop(carrot["Id"], growth, ash)


def audit(folder, source):
    mode = (folder/"shaft").read_text()
    restart = mode == "carrot-resume"
    mark = mode != "carrot-control"
    check_archive(folder)
    check_package(folder, "SeasonObserver")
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

    def observe(path, **state):
        crop = sample(path, **state)
        require(crop.plant == original.plant, f"Changed crop at {path.stem}")
        crop.ash.check_balance(original.ash, path.stem)
        return crop

    require(sample(opened.path, carried=restart) == original, "Changed crop, cargo or stock on load")
    paid = original
    if restart:
        check_restart(read_world(source), read_world(opened.path))
    else:
        reopen(folder, source)
        observe(folder/"plot.timber", ordered=mark)
        require(log.count("wildfire_fertilize_tool_applied cell_count=1 remove=false total_fertilize_designations=1")
                == int(mark), "Missing or repeated brush order")
        if mark:
            paid = observe(folder/"satchel.timber", carried=True)
    check_flags(log, original.ash.flags, paid.ash.flags)
    if mark:
        observe(folder/"applied.timber", treated=True)
    result = observe(end.path, treated=mark)
    require(result.growth > original.growth, "Stalled growth")
    require(result.ash.flags == (20, 20), "Gatherers did not refill the flags by dawn")
    return result.growth


def flag_units(entities):
    units = []
    for x in (68, 69):
        flag = at(entities, "GathererFlag.Folktails", x, 68, 5)["Components"]
        require(not flag.get("GatherablePrioritizer", {}).get("PrioritizedGatherable"), "Changed flag priority")
        goods = flag.get(OUTPUT, {}).get("Storage", {}).get("Goods", [])
        units.append(sum(g["Amount"] for g in goods if g["Good"] == "FertileAsh"))
    return tuple(units)


def recovery_stock(path, *, fallen=False):
    reading = Reading(path, 128)
    entities = {e["Id"]: e for e in read_world(path)["Entities"]}
    ash = ledger(reading, entities)
    require(not ash.farmers, "Fertilizer in transit before marking the plot")
    # The upper shaft loses its landing surface during reconstruction.
    # Its one unit joins the two below without overflowing the cell.
    upper = 96 + 128 * (62 + 128 * 6)
    lower = upper - 128*128
    deposits = tuple(reading.air[cell] >> 9 & 63 for cell in (lower, upper))
    require(deposits == ((3, 0) if fallen else (2, 1)), f"Unexpected shaft ash at {path.stem}")
    return ash


def check_recovery(fire, cooled, built):
    check_archive(fire)
    require((fire/"factory-day").read_text() == "paper-dry", "Expected the dry warehouse fire")
    require(len({digest(f/"player-package.json") for f in (fire, cooled, built)}) == 1, "Mixed recovery builds")
    audit_cooling(cooled, fire/"end.timber")
    audit_shaft(built, cooled/"end.timber")
    original = recovery_stock(fire/"end.timber")
    collected = recovery_stock(cooled/"end.timber")
    collected.check_balance(original, "cooling")
    for stage in ("opening", "refused", "ordered"):
        require(recovery_stock(built/f"{stage}.timber") == collected, f"Changed ash at {stage}")
    recovery_stock(built/"built.timber", fallen=True).check_balance(original, "reconnection")
    final = recovery_stock(built/"end.timber", fallen=True)
    final.check_balance(original, "reconstruction")
    require(original.flags == (0, 0) and all(0 < n < 20 for n in collected.flags)
            and final.flags == (20, 20), "Expected ordinary ash collection through reconstruction")


def check_growth(treated, restarted, untreated_gain, rewind):
    # An earlier native opening can add one growth tick by dawn. Bound it
    # by the control rate and the maximum 10% bonus, even for a full dose.
    require(rewind in (0, 1), "Unexpected native clock change")
    limit = rewind * untreated_gain * 1.10 / 768
    require(0 <= restarted - treated <= limit, "Carrot growth changed beyond the extra native tick")


def compare(fire, cooled, built, marked, control, resumed):
    check_recovery(fire, cooled, built)
    source = built/"end.timber"
    trials = marked, control, resumed
    require([(f/"shaft").read_text() for f in trials] == ["carrot", "carrot-control", "carrot-resume"],
            "Expected a marked plot, control and satchel reload")
    treated = audit(marked, source)
    untreated = audit(control, source)
    restarted = audit(resumed, marked/"satchel.timber")
    # The saved day fraction at tick 5 is just below 5/768. Timberborn can
    # reopen it at tick 4. Measure this before play and still require the
    # exact fire step, phase and elapsed native ticks at application.
    pickup = Reading(marked/"satchel.timber", 128)
    opened = Reading(resumed/"opening.timber", 128)
    rewind = pickup.time - opened.time
    saved_fraction = read_world(pickup.path)["Singletons"]["DayNightCycle"]["DayProgress"]
    require(rewind == 0 or (rewind == 1 and opened.time % 768 == int(saved_fraction * 768)),
            "Unexpected pickup clock on load")

    def application(folder, origin):
        path = folder/"applied.timber"
        r = Reading(path, 128)
        return r.tick, r.time - origin.time, r.phase, r.cells[CELL], r.air

    require(application(marked, pickup) == application(resumed, opened), "Application changed on reload")
    start = sample(source).growth
    before = sample(marked/"applied.timber", treated=True)
    after = sample(resumed/"applied.timber", treated=True)
    require(before.ash == after.ash and abs(after.growth - before.growth) <= rewind * (untreated - start) / 768,
            "Stock or crop changed at application")
    require(untreated < min(treated, restarted), "Recovered ash did not improve growth")
    check_growth(treated, restarted, untreated - start, rewind)
    print("Native ticks from day start at pickup and paused reload", pickup.time % 768, opened.time % 768)
    print("Day 455 growth in percentage points")
    for name, final in zip(("marked", "control", "reloaded"), (treated, untreated, restarted)):
        print(name, round(100 * (final - start), 4))


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
