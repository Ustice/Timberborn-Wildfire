"""Compare final ownership in two verified 64-tick replays of the same farm."""
import argparse
from collections import Counter
import json
import struct
import zipfile
from pathlib import Path

from check import digest, require, tick_samples
from owned_grid import world_grid

SIDE = 256
# Dispatch family, packed material and companion for one new plant.
# The membership trace groups blueberry bushes with field crops.
GROWTH = {
    "Birch": ("+Tree", 0x1102, 0x500C04),
    "Oak": ("+Tree", 0x110F, 0x500C04),
    "Pine": ("+Tree", 0x1308, 0x500C04),
    "BlueberryBush": ("+Crop", 0x1101, 0x500A02),
}


def position(entity):
    point = entity["Components"]["BlockObject"]["Coordinates"]
    return entity["Template"], point["X"], point["Y"], point["Z"]


def owners(opening, closing):
    """Only new crops, trees and bushes can acquire run-local IDs."""
    _, initial, source = opening
    _, grid, world = closing
    identities = {0: None}
    for target, owner in initial.entities.items():
        require(grid.entities.get(target) == owner, "Original binding changed")
        identities[target] = owner
    for target in grid.entities.keys() - initial.entities.keys():
        owner = grid.entities[target]
        require(owner not in source and owner in world, "Reused an old identity for a new binding")
        site = position(world[owner])
        require(site[0] in GROWTH or site[0] in ("Carrot", "Sunflower"), "Unexpected new owner")
        identities[target] = site
    require(len(set(identities.values())) == len(identities), "Duplicate owner")
    return identities


def standing_plants(state):
    return {key: position(entity) for key, entity in state[2].items()
            if entity["Template"] in GROWTH}


def births_since(initial, closing):
    current = standing_plants(closing)
    require(all(current.get(key) == site for key, site in initial.items()), "Original plants changed")
    return Counter(current[key] for key in current.keys() - initial.keys())


def compare(opening, reference, candidate, births):
    key, a, _ = reference
    current, b, _ = candidate
    require(key[0] == current[0], "Fire header changed")
    require(not a.pending and not b.pending and a.air == b.air, "Pending changes or transport differ")
    standing = standing_plants(opening)
    require(not births_since(standing, reference), "Use a reference without new trees or bushes")
    growth = births_since(standing, candidate)
    expected = Counter(GROWTH[kind][0] for kind, *_ in growth)
    require(expected == births and all(n == 1 for n in growth.values()), "Plant arrivals disagree")
    left, right = owners(opening, reference), owners(opening, candidate)
    require(set(right.values()) == set(left.values()) | growth.keys(), "Missing or extra owner")

    pairs = Counter(zip(a.targets, b.targets, strict=True))
    for target in check_layers(a, b, growth, right):
        require(pairs.pop((0, target), 0) == 1, "Plant must occupy one cell")
    for i, j in pairs:
        require(i in left and j in right and left[i] == right[j], "Target changed")
    return sorted(growth), sum(n for (i, j), n in pairs.items() if i != j)


def check_layers(a, b, growth, identities):
    """Apply only the material changes expected at the base of each new plant."""
    cells, companion, slots = map(bytearray, (a.cells, a.companion, a.slots))
    targets = []
    for plant in growth:
        kind, x, y, z = plant
        require(0 <= x < SIDE and 0 <= y < SIDE and 0 <= z < 33, "Plant outside the map")
        i = x + SIDE * (y + SIDE * z)
        require(a.targets[i] == 0 and identities.get(b.targets[i]) == plant, "Wrong plant target")
        targets.append(b.targets[i])
        old, = struct.unpack_from("<H", cells, 2 * i)
        require(not old & 0x130F and struct.unpack_from("<I", companion, 4 * i) == (1,)
                and struct.unpack_from("<I", slots, 4 * i) == (0,), "Plant displaced existing material")
        _, material, properties = GROWTH[kind]
        struct.pack_into("<H", cells, 2 * i, old | material)
        struct.pack_into("<I", companion, 4 * i, properties)
        struct.pack_into("<I", slots, 4 * i, 1)
    require((cells, companion, slots) == (b.cells, b.companion, b.slots), "Material planes changed")
    return targets


def read(path, *, opening=False):
    with zipfile.ZipFile(path) as archive:
        world = json.loads(archive.read("world.json"))
    state = world_grid(world, side=SIDE)
    require(len(state[2]) == len(world["Entities"]), "Duplicate native identity")
    clock = world["Singletons"]["DayNightCycle"]
    elapsed = clock["DayNumber"] * 768 + round(clock["DayProgress"] * 768) - 74498
    check_clock(state[0], elapsed, opening)
    return state


def check_clock(key, elapsed, opening):
    # The last two possible native ticks have the same committed fire step.
    expected = (0,) if opening else (64, 65)
    require(elapsed in expected, "Wrong point in the farm replay")
    steps, phase = divmod(4 + 3 * elapsed, 5)
    tick, = struct.unpack_from("<I", key[0], 20)
    require(tick == 44068 + steps and key[1] == phase * 2000000, "Fire clock diverged")


def closing(folder):
    require((folder / "local-verify").is_file(), "Expected an audited replay")
    final, = (folder / "copy").glob("*.autosave.timber")
    rows = tick_samples((folder / "game.log").read_text(), "wildfire_owned_runtime_profile", 44068, 44107)
    events = Counter(change for row in rows for change in row["member_changes"].split(",") if change != "none")
    return read(final), events


def replay(base, other):
    def source(folder):
        return folder / "copy" / (folder.name + ".timber")

    require(digest(source(base)) == digest(source(other)), "Different opening saves")
    opening = read(source(base), opening=True)
    reference, baseline = closing(base)
    require(not baseline["+Tree"], "Reference reported tree births")
    candidate, events = closing(other)
    # Keep negative counts so a missing field crop cannot disappear in subtraction.
    events.subtract(baseline)
    growth, changed = compare(opening, reference, candidate, events)
    # Timberborn draws a new wind during this interval. Report it, never
    # infer identical weather or routes from matching material planes.
    print("New plants", growth, "renumbered cells", changed, "same closing wind", reference[0][2] == candidate[0][2])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path, help="Recording without new trees or bushes")
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    replay(args.reference, args.candidate)
