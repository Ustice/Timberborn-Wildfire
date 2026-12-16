"""Diagnose differing fuel in a four-pine replay without waiving exact equality."""

# Fixture-specific vertical profiles. Include flammability and presence, exclude water.
PROFILES = {
    "Pine": (0x1308,) * 3,
    "Birch": (0x1102,) * 2,
    "Oak": (0x110f,) * 3,
    "BlueberryBush": (0x1101,),
}
WATER = 0x0c00


def new_tree_cells(start, grown, other):
    """Only attribute complete new plants over previously vacant, equally wet sites."""
    for base in grown.plants.keys() - start.plants.keys() - other.plants.keys():
        if abs(base % 100 - 23) <= 16:
            continue
        profile = PROFILES.get(grown.plants[base], ())
        progress = grown.growth.get(base, 1)
        if not 0 <= progress <= 1:
            continue
        profile = tuple(word for level, word in enumerate(profile) if level == 0 or progress > level / len(profile))
        cells = range(base, base + len(profile) * 5000, 5000)
        if all(i < len(grown.cells) and not (start.cells[i] & ~WATER or other.cells[i] & ~WATER)
               and grown.cells[i] == (other.cells[i] | expected)
               for i, expected in zip(cells, profile)):
            yield from cells


def explain(start, left, right, changes):
    original = set(new_tree_cells(start, left, right))
    replay = set(new_tree_cells(start, right, left))
    return (len(changes & original), len(changes & replay), sorted(changes - original - replay))
