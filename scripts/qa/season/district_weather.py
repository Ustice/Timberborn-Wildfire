"""Compare the same district and ignition with native weather or a deferred wind change."""
import hashlib
import json
import math
from pathlib import Path
import sys
import zipfile

from check import player_steps, require
from factory_day import audit, BELL_MODES, GATE_MODES, PAPER

# Original world.json inside the private Day 452 save. The held copy may differ
# only in the time of the next wind change.
WORLD = "cd2d6027a1b98aa65d7458fd01f15ac36ac67cb448ce6243b6196d16466bd40b"


def verify_source(source, held):
    with zipfile.ZipFile(source) as archive:
        world = archive.read("world.json")
    if held:
        later = b'"NextWindChangeTime":453.25'
        require(world.count(later) == 1, "Wind change was not deferred until after dawn")
        world = world.replace(later, b'"NextWindChangeTime":452.5132')
    require(hashlib.sha256(world).hexdigest() == WORLD, "Unexpected change to the warehouse district")


def read_wind(trace, ticks, held):
    samples = {}
    for line in trace.splitlines():
        tick, x, y, strength = line.split("\t")
        sample = dx, dy, speed = float(x), float(y), float(strength)
        require(sample == (0, 0, 0) or (0 < speed <= 1 and abs(math.hypot(dx, dy) - 1) < 1e-5),
                "Invalid wind")
        require(int(tick) not in samples, "Repeated wind sample")
        samples[int(tick)] = sample
    require(samples and list(samples) == list(ticks), "Wind samples missing or out of order")
    if held:
        require(len(set(samples.values())) == 1, "Wind changed in held trial")
    return samples


def match_plume_wind(left, right, minimum_ticks):
    """Check the weather from the common reload through the last street sample."""
    def trace(folder):
        ticks = [tick for _, tick in player_steps(folder)]
        require(len(ticks) >= minimum_ticks and ticks == list(range(ticks[0], ticks[0] + len(ticks))),
                "Incomplete fire clock during plume")
        return read_wind((folder / "wind.tsv").read_text(), ticks, held=False)

    wind = trace(left)
    require(wind == trace(right), "Different fire ticks or wind during plume")
    return list(wind)


def read_trial(folder):
    mode = (folder / "factory-day").read_text()
    require(mode in ("paper", "paper-held", *BELL_MODES, *GATE_MODES), "Expected a paper warehouse trial")
    held = mode != "paper"
    source = folder / "copy" / (folder.name + ".timber")
    verify_source(source, held)
    opening, fields = audit(folder, source)
    wind = read_wind((folder / "wind.tsv").read_text(), fields, held)
    print(mode, "wind changes", [(t, sample) for t, sample in wind.items() if sample != wind.get(t-1)])
    return opening, fields, wind


def burning_tiles(rows):
    return {i % (128*128) for i, (cell, _) in rows.items() if cell >> 13 and cell & 15}


def warehouse_spread(tiles):
    # The pinned Cw180 LargeWarehouse is three by three. Merge levels so
    # fire on its roof does not count as spread beyond the footprint.
    origin = PAPER % (128 * 128)
    footprint = {origin - dx - 128*dy for dx in range(3) for dy in range(3)}
    first_other = next((t for t, hot in tiles.items() if hot - {origin}), None)
    first_outside = next((t for t, hot in tiles.items() if hot - footprint), None)
    changes = [(t, origin in hot) for t, hot in tiles.items()
               if (origin in hot) != (origin in tiles.get(t - 1, set()))]
    return first_other, first_outside, changes


def first_differences(left, right):
    require(list(left) == list(right), "Different observation clocks")
    first = {}
    for tick, rows in left.items():
        other = right[tick]
        if rows == other:
            continue
        first.setdefault("active rows", tick)
        for i in rows.keys() | other.keys():
            # An absent row is inactive. Its underlying cold fuel and terrain
            # are unknown, so compare only the properties that imply activity.
            cell, air = rows.get(i, (0, 0))
            other_cell, other_air = other.get(i, (0, 0))
            for key, change in (("flame", (cell ^ other_cell) & 0xe000), ("heat", (cell ^ other_cell) & 0xf0),
                                ("smoke", (air ^ other_air) & 0x38), ("ash", (air ^ other_air) & 0xe00)):
                if change:
                    first.setdefault(key, tick)
        if len(first) == 5:
            break
    return first


def compare(left, right):
    require(left.resolve() != right.resolve(), "Cannot compare a trial to itself")
    modes = {(folder / "factory-day").read_text() for folder in (left, right)}
    require(modes <= {"paper", "paper-held"} or modes <= {"paper-watch", "paper-staff"}
            or modes <= {"paper-dry", "paper-room"} or modes <= {"paper-ready", "paper-room"}
            or modes <= {"paper-pond", "paper-bank"} or modes <= set(GATE_MODES),
            "Compare matched warehouse fixtures")
    (a, first, lw), (b, second, rw) = map(read_trial, (left, right))
    require((a.time, a.phase, a.seed, a.cells, a.air) == (b.time, b.phase, b.seed, b.cells, b.air),
            "Different opening fields or clock")
    # observed_steps in the audit has already checked each archive against its receipt.
    packages = [json.loads((folder / "player-package.json").read_text()) for folder in (left, right)]
    require(packages[0] == packages[1], "Different player packages")
    require(lw[1] == rw[1], "Different opening wind")
    print("First difference", first_differences(first, second), "wind", next((t for t in lw if lw[t] != rw[t]), None))
    for fields in (first, second):
        history = {tick: burning_tiles(rows) for tick, rows in fields.items()}
        other, outside, changes = warehouse_spread(history)
        print("First other tile", other, "outside warehouse footprint", outside, "origin transitions", changes)
        tiles = list(history.values())
        print("Burning horizontal tiles peak", max(map(len, tiles)), "ever", len(set.union(*tiles)), "dawn", len(tiles[-1]))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
