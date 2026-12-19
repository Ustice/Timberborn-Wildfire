"""Compare soil and Wildfire at surviving tree bases during the pinned midgame replay."""
import base64
import math
import struct
import sys
from collections import Counter
from pathlib import Path
from uuid import UUID

from check import Reading, check_archive, observed_steps, require
from district import world
from owned_grid import read_grid


def soil_slot(column, height):
    # Timberborn reserves the first slot for a sentinel if the bottom voxel is air.
    require(0 < height < len(column) and column[height - 1:height + 1] == ["1", "0"],
            "Tree base is not on soil")
    return int(column[0] == "0") + sum(
        column[z - 1:z + 1] == ["1", "0"] for z in range(1, height))


def read_roots(path):
    data = world(path)
    state = data["Singletons"]
    terrain = state["TerrainMap"]["Voxels"]["Array"].split()
    levels = list(map(float, state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()))
    raw = base64.b64decode(state["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")[1], validate=True)
    grid = read_grid(raw)
    area = 128 * 128
    require(not grid.pending and len(terrain) == 23 * area and not len(levels) % area, "Unexpected midgame grid")
    roots = {}
    for entity in data["Entities"]:
        species = entity["Template"]
        if species not in ("Birch", "Pine", "Oak", "Maple"):
            continue
        pos = entity["Components"]["BlockObject"]["Coordinates"]
        xy, z = pos["Y"] * 128 + pos["X"], pos["Z"]
        index = xy + z * area
        cell, = struct.unpack_from("<H", grid.cells, index * 2)
        owner = UUID(entity["Id"])
        if not cell & 15 or not cell & 0x1000 or grid.entities.get(grid.targets[index]) != owner:
            continue
        slot = soil_slot(terrain[xy::area] + ["0"], z)
        level = levels[slot * area + xy]
        word, = struct.unpack_from("<I", grid.companion, index * 4)
        require(math.isfinite(level) and level >= 0 and (word >> 22 & 7) == 1, "Unexpected tree source")
        roots[owner, species, index] = (level > 0, bool(word >> 25 & 7), not cell & 0xc00)
    return roots


def compare(folder):
    opening, prior, end = (read_roots(folder / f"{tag}.timber") for tag in ("opening", "day-453", "end"))
    same = opening.keys() & prior.keys() & end.keys()
    clean = {key for key in same if opening[key][:2] == prior[key][:2] == (False, False)}
    reached = {key for key in clean if end[key][0]}
    tainted = {key for key in reached if end[key][1]}
    dry = {key for key in tainted if end[key][2]}
    print("Newly exposed roots", len(reached), "tainted", len(tainted), "dry and tainted", len(dry))
    print("Exposed by species", dict(sorted(Counter(key[1] for key in reached).items())))
    require(reached and tainted, "No previously clean tree acquired contamination")
    return len(reached), len(tainted), len(dry)


def burn(folder):
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log and "BADTIDE reviewed contaminated oak" in log,
            "Missing review or failed test")
    steps = observed_steps(folder, log)
    root = 210444  # (12, 108, 12)
    before, reviewed = (read_roots(folder / f"{name}.timber") for name in ("opening", "review"))
    key, = [k for k in before if k[1:] == ("Oak", root)]
    require(before[key] == (True, False, True), "Expected stale dry fuel on polluted ground after reload")
    require(reviewed[key] == (True, True, True), "Dry oak did not pick up native contamination")
    states = [Reading(folder / f"{name}.timber", 128) for name in ("opening", "review", "burning", "fallout", "deposits", "end")]
    require([tick for _, tick in steps] == list(range(states[0].tick + 1, states[-1].tick + 1)),
            "Missing or repeated fire steps")
    require(not any(states[1].air) and not any(word >> 13 for word in states[1].cells), "Expected a quiet site")
    require(any((s.cells[root] & 15) < (states[1].cells[root] & 15) for s in states[2:]), "No oak fuel used")
    for s in states:
        smoke = sum(1 for v in s.air if v & 56 and v & 448)
        tainted = sum((v >> 9) & 3 for v in s.air if v & 0x7000 and not v & 0x8000)
        print(s.path.stem, "tick", s.tick, "root fuel", s.cells[root] & 15,
              "contaminated smoke cells", smoke, "settled contaminated ash", tainted)
    require(not states[-1].cells[root] & 0xe0f0, "Oak is still hot")
    require(any(v & 0x600 and v & 0x7000 and not v & 0x8000 for v in states[-1].air),
            "No settled contaminated ash at the final checkpoint")


def ash_in_transit(path):
    from soap import soap_stock

    entities = {e["Id"]: e for e in world(path)["Entities"]}
    stock = soap_stock(entities)
    carrier, = [key for key, store, good, n in stock
                if store == "GoodCarrier" and good == "ContaminatedAsh" and n == 1]
    reservation = entities[carrier]["Components"]["GoodReserver"]["CapacityReservation"]
    flag, store = reservation["Inventory"].split(":")
    require(store == "Wildfire.FertileAshOutput" and
            reservation["GoodAmount"] == {"Good": "ContaminatedAsh", "Amount": 1},
            "Missing place for incoming ash")
    require(entities[flag]["Components"]["GatherablePrioritizer"]["PrioritizedGatherable"]
            == "ContaminatedAshField", "Lost gathering priority")
    job = entities[carrier]["Components"]["Wildfire.AshHarvestExecutor"]
    require(job["Workplace"] == flag and job["AshContamination"] > 0, "Unexpected gathering job")
    return stock, carrier, flag, job, reservation


def check_delivery_reload(folder):
    source = folder / "copy" / (folder.name + ".timber")
    opening = folder / "opening.timber"
    before, after = Reading(source, 128), Reading(opening, 128)
    require(before.tick == after.tick and before.cells == after.cells and before.air == after.air,
            "Fire or settled ash changed on reload")
    expected = ash_in_transit(source)
    require(ash_in_transit(opening) == expected, "Stock, carrier or destination changed on reload")
    stock, carrier, flag, _, _ = expected
    stock.remove((carrier, "GoodCarrier", "ContaminatedAsh", 1))
    stock.append((flag, "Inventory:Wildfire.FertileAshOutput", "ContaminatedAsh", 1))
    return sorted(stock)


def soap_batch(folder):
    from soap import soap_stock, soap_workshop

    resume = (folder / "badtide-soap").read_text() == "resume"
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Failed production trial")
    steps = observed_steps(folder, log)
    targets = {91297, 91298}  # (33, 73, 5) and (34, 73, 5)
    if resume:
        delivered = check_delivery_reload(folder)
        names = ("opening", "flag", "end")
    else:
        require("GROVE tick=" in log, "No controlled burn")
        roots = read_roots(folder / "review.timber")
        dry = {index for (_, species, index), flags in roots.items()
               if species == "Oak" and flags == (True, True, True)}
        require(targets <= dry, "Expected two dry oaks on contaminated soil with contaminated fuel")
        names = ("opening", "review", "oil", "flag", "delivery", "end")

    ticks = {}
    for name in names:
        path = folder / f"{name}.timber"
        field = Reading(path, 128)
        ticks[name] = field.tick
        entities = {e["Id"]: e for e in world(path)["Entities"]}
        entries = soap_stock(entities)
        goods = Counter()
        for key, _, good, amount in entries:
            goods[entities[key]["Template"], good] += amount
        settled = sum((v >> 9) & 3 for v in field.air if v & 0x7000 and not v & 0x8000)
        print(name, field.tick, "settled contaminated ash", settled, dict(goods))
        if not resume and name in ("opening", "review"):
            require(not any(field.air) and not entries, "Expected no initial ash, oil or soap")
            require(all((field.cells[i] & 15) == 15 for i in targets), "Expected intact oaks")
        if name == "oil":
            require(goods["Gristmill.Folktails", "WildfireSunflowerOil"] > 0, "Missing pressed oil")
        if name == "flag":
            require(settled and goods["GathererFlag.Folktails", "ContaminatedAsh"] > 0,
                    "Expected contaminated ash both on the ground and in the flag")
            if resume:
                require(entries == delivered, "The carried unit did not transfer exactly once to the reserved flag")
        if name in ("delivery", "end"):
            shop, = (e for e in entities.values() if e["Template"] == "Herbalist.Folktails")
            stock = soap_workshop(shop)
            if name == "delivery":
                require(stock["ContaminatedAsh"] > 0, "No ash delivery")
            else:
                require(stock["WildfireSoap"] == 4 and stock["Badwater"] == 1,
                        "Expected four bars of soap and one unit of badwater")
                require(all((field.cells[i] & 15) < 15 for i in targets), "Expected both oaks to lose fuel")

    require(ticks["opening"] < ticks["flag"] < ticks["end"], "Unexpected pickup order")
    if not resume:
        require(ticks["review"] < ticks["flag"] < ticks["delivery"] < ticks["end"] and
                ticks["opening"] < ticks["oil"] < ticks["end"], "Unexpected delivery order")
    require([tick for _, tick in steps] == list(range(ticks["opening"] + 1, ticks["end"] + 1)),
            "Missing or repeated fire steps")


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    check_archive(folder)
    if (folder / "badtide-soap").exists():
        soap_batch(folder)
    elif (folder / "badtide-burn").exists():
        burn(folder)
    else:
        compare(folder)
