"""Check native water against wet fuel at the three quiet midgame save boundaries."""
import base64
import json
import math
import struct
import sys
import zipfile
from collections import Counter
from pathlib import Path
from typing import NamedTuple
from uuid import UUID

from check import require
from owned_grid import read_grid
from midgame import audit


# Low byte of each little-endian material companion word in the owned save.
WATER, BADWATER = 8, 9


def wet_cells(columns, terrain, cell_count, area):
    """Native storage is layer-major. Match z before projecting anything to the map."""
    require(len(columns) % area == len(terrain) % area == cell_count % area == 0, "Partial layer")
    wet = {}
    for ordinal, entry in enumerate(columns):
        if entry == "0":
            continue
        depth, contamination, overflow, floor, _ = entry.split(":")
        depth, contamination, overflow = map(float, (depth, contamination, overflow))
        floor = int(floor)
        require(floor >= 0 and all(math.isfinite(v) and v >= 0 for v in (depth, contamination, overflow)),
                "Invalid native column")
        if depth == 0:
            continue
        require(floor + math.ceil(depth) <= cell_count // area, "Water outside the fire grid")
        for z in range(floor, floor + math.ceil(depth)):
            cell = ordinal % area + area * z
            require(cell not in wet, "Overlapping native columns")
            require(cell >= len(terrain) or terrain[cell] == "0", "Water inside solid terrain")
            wet[cell] = BADWATER if contamination > 0 else WATER
    return wet


def coverage(columns, terrain, cells, area):
    wet = wet_cells(columns, terrain, len(cells), area)
    fuel = {i for i, value in enumerate(cells) if value & 15 and value & 0x1000}
    soaked = wet.keys() & fuel
    # This fixture has sustained contact. Thin films and evaporating fuel
    # in other settlements need not be saturated.
    require(all((cells[i] >> 10 & 3) == 3 for i in soaked), "Unsaturated fuel in water")
    return wet, fuel, soaked


def check_liquids(wet, terrain, owners, companion, area):
    """A body takes priority over the baseline, and exposed soil over water."""
    require(len(companion) == 4 * len(owners), "Mismatched material planes")
    expected = {}
    for cell, kind in wet.items():
        if owners[cell]:
            continue
        below = cell - area
        if 0 <= below < len(terrain) and terrain[below] != "0":
            continue
        expected[cell] = kind
    # Walk the entire plane to catch water left in a formerly wet channel.
    actual = {i: kind for i, kind in enumerate(companion[::4]) if kind in (WATER, BADWATER)}
    if actual != expected:
        missing = len(expected.keys() - actual.keys())
        extra = len(actual.keys() - expected.keys())
        changed = sum(expected[i] != actual[i] for i in expected.keys() & actual.keys())
        raise ValueError(f"Saved liquid material differs from native water ({missing} missing, "
                         f"{extra} extra, {changed} changed class)")
    counts = Counter(actual.values())
    return dict(clean=counts[WATER], contaminated=counts[BADWATER])


def contact_pairs(soaked, dry, area, identity):
    # A dry platform above a wet plant does not demonstrate different readings
    # within one object. Both material cells must bind to the same native ID.
    return {i for i in soaked if i + area in dry and identity(i) == identity(i + area)}


class FuelAboveWater(NamedTuple):
    # Both groups are above native water. Fuel can retain moisture after the water leaves.
    dry: dict[int, tuple[UUID, int]]
    damp: dict[int, tuple[UUID, int]]


def fuel_above_water(fuel, soaked, cells, material):
    exposed = FuelAboveWater({}, {})
    for i in fuel - soaked:
        group = exposed.damp if cells[i] & 0x0c00 else exposed.dry
        group[i] = material(i)
    return exposed


def check_crossings(wet, soaked, dry, previous, area):
    def contacts(slots):
        # Start with native water so disappearing fuel cannot hide a crossing.
        reached = wet.keys() & slots.keys()
        for cell in reached:
            require(soaked.get(cell) == slots[cell], f"Lost or rebound submerged fuel at {cell}")
            above = cell + area
            if above in previous.dry and above not in wet:
                require(dry.get(above) == previous.dry[above], f"Lost dry fuel above contact at {cell}")
        return reached

    return contacts(previous.dry), contacts(previous.damp)


def tile_summary(wet, soaked, pairs, newly_wet):
    # Each digit is a two-by-two map tile. Preserve the separate observations
    # as four flags so a dry top cannot hide liquid underneath it.
    tiles = [0] * (64 * 64)
    for bit, indices in enumerate((wet, soaked, pairs, newly_wet)):
        for cell in indices:
            tiles[(63 - cell // 128 % 128 // 2) * 64 + cell % 128 // 2] |= 1 << bit
    return "".join(format(value, "x") for value in tiles)


def summarize(file, reading, previous):
    with zipfile.ZipFile(file) as archive:
        world = json.loads(archive.read("world.json"))
    state = world["Singletons"]
    columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    terrain = state["TerrainMap"]["Voxels"]["Array"].split()
    require(len(terrain) == 128 * 128 * 23 and len(reading.cells) == 128 * 128 * 33, "Wrong dimensions")
    wet, fuel, soaked = coverage(columns, terrain, reading.cells, 128 * 128)
    require(soaked and not any(word & 0xe0f0 for word in reading.cells), "Expected quiet flooded fuel")
    raw = base64.b64decode(state["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")[1], validate=True)
    grid = read_grid(raw)
    require(not grid.pending, "Unexpected pending commands")
    liquid = check_liquids(wet, terrain, grid.targets, grid.companion, 128 * 128)

    def identity(cell):
        return grid.entities[grid.targets[cell]]

    def material(cell):
        return identity(cell), struct.unpack_from("<I", grid.slots, 4 * cell)[0]

    exposed = fuel_above_water(fuel, soaked, reading.cells, material)
    pairs = contact_pairs(soaked, exposed.dry, 128 * 128, identity)
    submerged = {i: material(i) for i in soaked}
    newly_wet, already_damp = check_crossings(wet, submerged, exposed.dry, previous, 128 * 128)

    names = {UUID(e["Id"]): e["Template"].split(".")[0] for e in world["Entities"]}

    def breakdown(indices):
        return dict(sorted(Counter(names[identity(i)] for i in indices).items()))

    # Pinned day 452 colony only. Crops can differ between runs, but the
    # submerged fuel and immediately adjacent tops persist at both clock rates.
    expected = {452: (301, 215), 453: (296, 210), 454: (371, 214)}
    require((len(soaked), len(pairs)) == expected[reading.day],
            f"Unexpected day {reading.day} coverage: {len(soaked)} submerged, {len(pairs)} same-owner dry tops")
    reached = breakdown(newly_wet)
    damp = breakdown(already_damp)
    if reading.day == 454:
        require(reached == {"Platform": 65, "VerticalPowerShaft": 7}, f"Unexpected dry-to-wet contacts: {reached}")
        require(damp == {"Platform": 5, "TripleFloodgate": 4}, f"Unexpected damp fuel contacts: {damp}")
        require(all(wet[i] == BADWATER for i in newly_wet | already_damp), "Expected badwater at new contacts")

    result = dict(day=reading.day, water=len(wet), liquid=liquid, fuel=len(fuel), soaked=len(soaked), dry=len(exposed.dry),
                  split=len(pairs), changed=len(newly_wet), touched=breakdown(soaked), mixed=breakdown(pairs),
                  reached=reached, damp_contacts=damp, map=tile_summary(wet, soaked, pairs, newly_wet))
    return result, exposed


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    records, _, _ = audit(folder)
    summaries = []
    prior = FuelAboveWater({}, {})
    for tag, reading in zip(("opening", "day-453", "end"), records):
        summary, prior = summarize(folder / (tag + ".timber"), reading, prior)
        summaries.append(summary)
    print(json.dumps(summaries))
