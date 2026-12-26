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
# Packed material on the one occupied layer of a new sapling in this fixture.
SAPLINGS = {"Birch": 0x1102, "Oak": 0x110F, "Pine": 0x1308}


def position(entity):
    point = entity["Components"]["BlockObject"]["Coordinates"]
    return entity["Template"], point["X"], point["Y"], point["Z"]


def owners(opening, closing):
    """Only newly planted crops and saplings can acquire run-local IDs."""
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
        require(site[0] in SAPLINGS or site[0] in ("Carrot", "Sunflower"), "Unexpected new owner")
        identities[target] = site
    require(len(set(identities.values())) == len(identities), "Duplicate owner")
    return identities


def tree_sites(state):
    return {key: position(entity) for key, entity in state[2].items()
            if entity["Template"] in SAPLINGS}


def births_since(initial, closing):
    current = tree_sites(closing)
    require(all(current.get(key) == site for key, site in initial.items()), "Original trees changed")
    return Counter(current[key] for key in current.keys() - initial.keys())


def compare(opening, reference, candidate, births):
    key, a, _ = reference
    current, b, _ = candidate
    require(key[0] == current[0], "Fire header changed")
    require(not a.pending and not b.pending and a.air == b.air, "Pending changes or transport differ")
    standing = tree_sites(opening)
    require(not births_since(standing, reference), "Use a reference without new trees")
    trees = births_since(standing, candidate)
    require(trees.total() == births and all(n == 1 for n in trees.values()), "Tree births disagree")
    left, right = owners(opening, reference), owners(opening, candidate)
    require(set(right.values()) == set(left.values()) | trees.keys(), "Missing or extra owner")

    pairs = Counter(zip(a.targets, b.targets, strict=True))
    for target in check_layers(a, b, trees, right):
        require(pairs.pop((0, target), 0) == 1, "Sapling must occupy one cell")
    for i, j in pairs:
        require(i in left and j in right and left[i] == right[j], "Target changed")
    return sorted(trees), sum(n for (i, j), n in pairs.items() if i != j)


def check_layers(a, b, trees, identities):
    """Apply only the material changes expected at the base of each new tree."""
    cells, companion, slots = map(bytearray, (a.cells, a.companion, a.slots))
    targets = []
    for tree in trees:
        kind, x, y, z = tree
        require(0 <= x < SIDE and 0 <= y < SIDE and 0 <= z < 33, "Sapling outside the map")
        i = x + SIDE * (y + SIDE * z)
        require(a.targets[i] == 0 and identities.get(b.targets[i]) == tree, "Wrong sapling target")
        targets.append(b.targets[i])
        old, = struct.unpack_from("<H", cells, 2 * i)
        require(not old & 0x130F and struct.unpack_from("<I", companion, 4 * i) == (1,)
                and struct.unpack_from("<I", slots, 4 * i) == (0,), "Sapling displaced existing material")
        struct.pack_into("<H", cells, 2 * i, old | SAPLINGS[kind])
        struct.pack_into("<I", companion, 4 * i, 0x500C04)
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
    return read(final), sum(row["member_changes"].split(",").count("+Tree") for row in rows)


def replay(base, other):
    def source(folder):
        return folder / "copy" / (folder.name + ".timber")

    require(digest(source(base)) == digest(source(other)), "Different opening saves")
    opening = read(source(base), opening=True)
    reference, count = closing(base)
    require(count == 0, "Reference reported births")
    candidate, births = closing(other)
    trees, changed = compare(opening, reference, candidate, births)
    # Timberborn draws a new wind during this interval. Report it, never
    # infer identical weather or routes from matching material planes.
    print("Saplings", trees, "renumbered cells", changed, "same closing wind", reference[0][2] == candidate[0][2])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path, help="Recording without new trees")
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    replay(args.reference, args.candidate)
