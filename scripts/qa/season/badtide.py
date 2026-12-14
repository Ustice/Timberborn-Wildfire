"""Check native water against wet fuel at the three quiet midgame save boundaries."""
import base64
import json
import math
import sys
import zipfile
from collections import Counter
from pathlib import Path
from uuid import UUID

from check import require
from iron import targets
from midgame import audit


def coverage(columns, terrain, cells, area):
    """Native storage is layer-major. Match z before projecting anything to the map."""
    require(len(columns) % area == len(terrain) % area == len(cells) % area == 0, "Partial layer")
    wet = set()
    for ordinal, entry in enumerate(columns):
        if entry == "0":
            continue
        depth, _, _, floor, _ = entry.split(":")
        depth, floor = float(depth), int(floor)
        require(math.isfinite(depth) and depth >= 0 and floor >= 0, "Invalid native column")
        if depth == 0:
            continue
        require(floor + math.ceil(depth) <= len(cells) // area, "Water outside the fire grid")
        for z in range(floor, floor + math.ceil(depth)):
            cell = ordinal % area + area * z
            require(cell not in wet, "Overlapping native columns")
            require(cell >= len(terrain) or terrain[cell] == "0", "Water inside solid terrain")
            wet.add(cell)
    fuel = {i for i, value in enumerate(cells) if value & 15 and value & 0x1000}
    soaked = wet & fuel
    # Quiet fixture only. Evaporation during a fire can lower the band in the same step.
    require(all((cells[i] >> 10 & 3) == 3 for i in soaked), "Unsaturated fuel in water")
    return wet, fuel, soaked


def contact_pairs(soaked, dry, area, identity):
    # A dry platform above a wet plant does not demonstrate different readings
    # within one object. Both material cells must bind to the same native ID.
    return {i for i in soaked if i + area in dry and identity(i) == identity(i + area)}


def tile_summary(wet, soaked, pairs, newly_wet):
    # Each digit is a two-by-two map tile. Preserve the separate observations
    # as four flags so a dry top cannot hide liquid underneath it.
    tiles = [0] * (64 * 64)
    for bit, indices in enumerate((wet, soaked, pairs, newly_wet)):
        for cell in indices:
            tiles[(63 - cell // 128 % 128 // 2) * 64 + cell % 128 // 2] |= 1 << bit
    return "".join(format(value, "x") for value in tiles)


def summarize(file, reading, previous_dry):
    with zipfile.ZipFile(file) as archive:
        world = json.loads(archive.read("world.json"))
    state = world["Singletons"]
    columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    terrain = state["TerrainMap"]["Voxels"]["Array"].split()
    require(len(terrain) == 128 * 128 * 23 and len(reading.cells) == 128 * 128 * 33, "Wrong dimensions")
    wet, fuel, soaked = coverage(columns, terrain, reading.cells, 128 * 128)
    require(soaked and not any(word & 0xe0f0 for word in reading.cells), "Expected quiet flooded fuel")
    raw = base64.b64decode(state["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")[1], validate=True)
    identity = targets(raw)
    names = {UUID(e["Id"]): e["Template"].split(".")[0] for e in world["Entities"]}
    dry = {i for i in fuel if not (reading.cells[i] & 0xc00)}
    pairs = contact_pairs(soaked, dry, 128 * 128, identity)
    newly_wet = {i for i in soaked if previous_dry.get(i) == identity(i)}

    def breakdown(indices):
        return dict(sorted(Counter(names[identity(i)] for i in indices).items()))

    result = dict(day=reading.day, water=len(wet), fuel=len(fuel), soaked=len(soaked), dry=len(dry),
                  split=len(pairs), changed=len(newly_wet), touched=breakdown(soaked), mixed=breakdown(pairs),
                  reached=breakdown(newly_wet), map=tile_summary(wet, soaked, pairs, newly_wet))
    return result, {i: identity(i) for i in dry}


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    records, _, _ = audit(folder)
    summaries = []
    prior = {}
    for tag, reading in zip(("opening", "day-453", "end"), records):
        summary, prior = summarize(folder / (tag + ".timber"), reading, prior)
        summaries.append(summary)
    print(json.dumps(summaries))
