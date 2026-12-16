"""Audit live tree fuel against the native growth of the unmodified midgame colony."""
import argparse
from pathlib import Path
from struct import unpack_from

from check import require
from midgame import audit
from owned_grid import checkpoint


# Occupied heights and per-layer fuel for this fixture.
TREES = {"Birch": (2, 2), "Pine": (3, 8), "Oak": (3, 15)}


def read_trees(path):
    _, grid, entities = checkpoint(path)
    targets = {entity: target for target, entity in grid.entities.items()}
    trees = {}
    deferred = 0
    for identity, entity in entities.items():
        spec = entity["Template"]
        parts = entity["Components"]
        if spec not in TREES or parts.get("LivingNaturalResource", {}).get("IsDead", False):
            continue
        height, capacity = TREES[spec]
        progress = parts.get("Growable", {}).get("GrowthProgress", 1)
        require(0 <= progress <= 1, "Invalid native growth")
        location = parts["BlockObject"]["Coordinates"]
        base = location["X"] + 128 * location["Y"] + 16384 * location["Z"]
        target = targets[identity]
        slots = []
        for level in range(height):
            cell = base + 16384 * level
            owned = grid.targets[cell] == target
            expected = level == 0 or progress > level / height
            require(owned == expected, f"{spec} at {base} has wrong layer {level} at growth {progress}")
            if not owned:
                deferred += 1
                continue
            require(grid.cells[2 * cell] & 15 == capacity, f"Unexpected unburned fuel at {cell}")
            slot, = unpack_from("<I", grid.slots, 4 * cell)
            slots.append((target, slot))
        trees[identity] = slots
    require(trees and deferred, "Expected a mix of living trees and unformed crowns")
    print(path.stem, "live trees", len(trees), "unformed layers", deferred)
    return trees


def compare(before, after):
    crossed = 0
    for tree in before.keys() & after.keys():
        previous, current = before[tree], after[tree]
        require(previous == current[:len(previous)], "Growth changed or lost an existing fuel identity")
        crossed += len(current) - len(previous)
    return crossed


def check(folder):
    audit(folder)
    before = read_trees(folder / "opening.timber")
    crossed = 0
    for file in ("day-453.timber", "end.timber"):
        current = read_trees(folder / file)
        crossed += compare(before, current)
        before = current
    require(crossed > 0, "No standing tree gained a layer")
    print("New layers on continuing trees", crossed)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    check(parser.parse_args().folder)
