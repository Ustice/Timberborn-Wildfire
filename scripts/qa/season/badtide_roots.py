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


def soap_batch(folder):
    from soap import soap_stock

    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log and "GROVE tick=" in log,
            "Expected a completed controlled burn")
    steps = observed_steps(folder, log)
    ticks = {}

    def stock(name):
        path = folder / f"{name}.timber"
        field = Reading(path, 128)
        ticks[name] = field.tick
        entities = {e["Id"]: e for e in world(path)["Entities"]}
        entries = soap_stock(entities)
        if name in ("opening", "review"):
            require(not any(field.air) and not entries, "Expected no initial ash, oil or soap")
        goods = Counter()
        for key, _, good, amount in entries:
            goods[entities[key]["Template"], good] += amount
        print(name, field.tick, "settled contaminated ash",
              sum((v >> 9) & 3 for v in field.air if v & 0x7000 and not v & 0x8000), dict(goods))
        return goods

    stock("opening")
    stock("review")
    require(stock("oil")["Gristmill.Folktails", "WildfireSunflowerOil"] > 0, "Missing pressed oil")
    require(stock("flag")["GathererFlag.Folktails", "ContaminatedAsh"] > 0, "Missing collected ash")
    require(stock("delivery")["Herbalist.Folktails", "ContaminatedAsh"] > 0, "No ash delivery")
    require(stock("end")["Herbalist.Folktails", "WildfireSoap"] == 4, "No full batch of soap")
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
