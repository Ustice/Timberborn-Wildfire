"""Compare final ownership in two verified 64- or 240-tick replays of the same farm."""
import argparse
from collections import Counter, defaultdict
from dataclasses import replace
import json
import re
import struct
import zipfile
from pathlib import Path

from check import digest, require, tick_samples
from native_membership import membership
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


def plant_family(kind):
    if kind in ("Carrot", "Sunflower"):
        return "Crop"
    require(kind in GROWTH, "Unexpected plant")
    return GROWTH[kind][0].removeprefix("+")


def completed_post(before, after):
    return (before["Template"] == "HaulingPost.Folktails" and position(before) == position(after)
            and "ConstructionSite" in before["Components"] and "ConstructionSite" not in after["Components"]
            and "Inventory:ConstructionSite" in after["Components"])


def check_recruit(grid, target, site, occupied):
    i = cell(site)
    _, material, properties = GROWTH[site[0]]
    require(grid.targets[i] == target and occupied[target] == 1, "Plant must occupy its own cell exactly once")
    packed, = struct.unpack_from("<H", grid.cells, 2 * i)
    require(packed & 0x130F == material and struct.unpack_from("<I", grid.companion, 4 * i) == (properties,)
            and struct.unpack_from("<I", grid.slots, 4 * i) == (1,), "Invalid new plant material")


def owners(opening, closing, events, ticks, occupied):
    """Match each run's actual admissions before comparing local target numbers."""
    _, initial, source = opening
    _, grid, world = closing
    identities = {0: None}
    expected = Counter()
    retired = set()
    for target, owner in initial.entities.items():
        require(grid.entities.get(target) == owner, "Original binding changed")
        identities[target] = owner
        if owner in source and owner not in world:
            require(not occupied[target], "Active material belongs to a retired owner")
            retired.add(owner)
            expected["-" + plant_family(source[owner]["Template"])] += 1

    recruits = set()
    for target in grid.entities.keys() - initial.entities.keys():
        owner = grid.entities[target]
        require(owner in world, "New binding lacks a native entity")
        site = position(world[owner])
        if owner in source:
            # The longer trial finishes one construction site with its original Guid.
            require(ticks == 240 and completed_post(source[owner], world[owner]), "Unexpected existing owner")
            identities[target] = owner
            expected["+Structure"] += 1
        else:
            expected["+" + plant_family(site[0])] += 1
            identities[target] = site
            if site[0] in GROWTH:
                check_recruit(grid, target, site, occupied)
                recruits.add(owner)
    require(expected["+Structure"] == int(ticks == 240), "Unexpected construction count")
    require(expected == events, "Saved membership disagrees with dispatches")
    require(len(set(identities.values())) == len(identities), "Duplicate owner")

    standing = {k: position(v) for k, v in world.items() if v["Template"] in GROWTH}
    require(standing.keys() - source.keys() == recruits, "Missing plant binding")
    for owner, entity in source.items():
        if entity["Template"] in GROWTH and not (ticks == 240 and owner in retired):
            require(standing.get(owner) == position(entity), "Original plants changed")
    return identities, {standing[k] for k in recruits}, retired


def original_growth(source, world):
    # Newly planted crops can have different identities and planting times.
    # Mature plants can lose the Growable component altogether.
    return {owner: entity["Components"]["Growable"] for owner, entity in world.items()
            if owner in source and "Growable" in entity["Components"]}


def compare(opening, reference, candidate, baseline, events, *, ticks=64, soil=((), ())):
    key, a, reference_world = reference
    current, b, candidate_world = candidate
    require(key[0] == current[0], "Fire header changed")
    require(not a.pending and not b.pending and a.air == b.air, "Pending changes or transport differ")
    pairs = Counter(zip(a.targets, b.targets, strict=True))
    counts_a, counts_b = Counter(), Counter()
    for (i, j), count in pairs.items():
        counts_a[i] += count
        counts_b[j] += count
    left, first, retired = owners(opening, reference, baseline, ticks, counts_a)
    right, second, gone = owners(opening, candidate, events, ticks, counts_b)
    require(retired == gone, "Different original owners retired")
    require(set(left.values()) - first == set(right.values()) - second, "Missing or extra owner")

    # The short trial can autosave a native tick later at the same fire step.
    if key[1] == current[1]:
        source = opening[2]
        require(original_growth(source, reference_world) == original_growth(source, candidate_world),
                "Original plant growth changed at the same native tick")

    # Add each run's unique plants to the other run's vacant cells.
    # The resulting materials must agree everywhere. Compare actual target
    # numbers separately, since Timberborn assigns IDs in arrival order.
    only_a, only_b = first - second, second - first
    filled, targets = add_growth(b, a, only_a, left, soil[0])
    for target in targets:
        require(pairs.pop((target, 0), 0) == 1, "Plant must occupy one cell")
    for target in check_layers(a, filled, only_b, right, soil[1]):
        require(pairs.pop((0, target), 0) == 1, "Plant must occupy one cell")
    for i, j in pairs:
        require(i in left and j in right and left[i] == right[j], "Target changed")
    return sorted(only_a), sorted(only_b), sum(n for (i, j), n in pairs.items() if i != j)


def cell(plant):
    _, x, y, z = plant
    require(0 <= x < SIDE and 0 <= y < SIDE and 0 <= z < 33, "Plant outside the map")
    return x + SIDE * (y + SIDE * z)


def check_layers(a, b, growth, identities, soil=()):
    filled, targets = add_growth(a, b, growth, identities, soil)
    require(filled.cells == b.cells and filled.companion == b.companion and filled.slots == b.slots,
            "Material planes changed")
    return targets


def soil_history(rows):
    """Replay only observed changes on the stock cold-fuel schedule."""
    history = defaultdict(list)
    for tick, sample in rows:
        if sample == "none":
            continue
        require(sample != "overflow", "Incomplete soil exchange trace")
        for record in sample.split(","):
            i, target, before, soil, after = map(int, record.split(":"))
            require(0 <= i < SIDE * SIDE * 33 and target > 0, "Invalid soil exchange site")
            require(0 <= before <= 0xFFFF and before & 0x1000 and before & 0xF and not before & 0xE0F0,
                    "Expected cold fuel for soil exchange")
            require(i % 48 == (tick - 1) % 48, "Wrong soil exchange group")
            require(not history[i] or history[i][-1][0] < tick, "Duplicate or reversed soil exchange")
            water = (before >> 10) & 3
            require(0 <= soil <= 3 and soil != water and after == water + (1 if soil > water else -1),
                    "Invalid soil exchange")
            history[i].append((tick, target, before, after))
    return history


def add_growth(a, b, growth, identities, soil=()):
    """Project material only. Keep both runs' original targets for the ownership check."""
    if not growth:
        return a, []
    history = soil_history(soil)
    cells, companion, slots = map(bytearray, (a.cells, a.companion, a.slots))
    targets = []
    for plant in growth:
        i = cell(plant)
        require(a.targets[i] == 0 and identities.get(b.targets[i]) == plant, "Wrong plant target")
        targets.append(b.targets[i])
        old, = struct.unpack_from("<H", cells, 2 * i)
        require(not old & 0x130F and struct.unpack_from("<I", companion, 4 * i) == (1,)
                and struct.unpack_from("<I", slots, 4 * i) == (0,), "Plant displaced existing material")
        _, material, properties = GROWTH[plant[0]]
        packed = old | material
        for _, target, before, after in history[i]:
            require(target == b.targets[i] and before == packed, "Soil exchange changed owner or prior material")
            packed = (packed & ~0xC00) | (after << 10)
        struct.pack_into("<H", cells, 2 * i, packed)
        struct.pack_into("<I", companion, 4 * i, properties)
        struct.pack_into("<I", slots, 4 * i, 1)
    return replace(a, cells=cells, companion=companion, slots=slots), targets


def read(path, ticks):
    with zipfile.ZipFile(path) as archive:
        world = json.loads(archive.read("world.json"))
    state = world_grid(world, side=SIDE)
    require(len(state[2]) == len(world["Entities"]), "Duplicate native identity")
    clock = world["Singletons"]["DayNightCycle"]
    elapsed = clock["DayNumber"] * 768 + round(clock["DayProgress"] * 768) - 74498
    check_clock(state[0], elapsed, ticks)
    return state


def check_clock(key, elapsed, ticks):
    # The short run may save one native tick later at the same committed step.
    expected = (64, 65) if ticks == 64 else (ticks,)
    require(elapsed in expected, "Wrong point in the farm replay")
    steps, phase = divmod(4 + 3 * elapsed, 5)
    tick, = struct.unpack_from("<I", key[0], 20)
    require(tick == 44068 + steps and key[1] == phase * 2000000, "Fire clock diverged")


def closing(folder, ticks):
    require((folder / "local-verify").is_file(), "Expected an audited replay")
    final, = (folder / "copy").glob("*.autosave.timber")
    log = (folder / "game.log").read_text()
    require(re.findall(r"^BASELINE complete ticks=(\d+) ", log, re.M) == [str(ticks)], "Wrong replay duration")
    end = 44068 + (4 + 3 * ticks) // 5
    rows = tick_samples(log, "wildfire_owned_runtime_profile", 44068, end)
    report = membership(rows)
    require("families" in report, "Missing dispatch membership families")
    # Older recordings have no per-site evidence and must preserve arrival wetness.
    soil = [(int(r["tick"]), r["soil_exchange"]) for r in rows if "soil_exchange" in r]
    require(not soil or len(soil) == len(rows), "Partial soil exchange trace")
    return read(final, ticks), report["families"], soil


def replay(base, other, ticks=64):
    def source(folder):
        return folder / "copy" / (folder.name + ".timber")

    require(digest(source(base)) == digest(source(other)), "Different opening saves")
    opening = read(source(base), 0)
    reference, baseline, first = closing(base, ticks)
    candidate, events, second = closing(other, ticks)
    left, right, changed = compare(opening, reference, candidate, baseline, events, ticks=ticks,
                                   soil=(first, second))
    if reference[0][1] != candidate[0][1]:
        print("Skipped native growth comparison because the autosaves are one native tick apart.")
    print("Reference only", left, "candidate only", right, "renumbered cells", changed,
          "same closing wind", reference[0][2] == candidate[0][2])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--ticks", type=int, choices=(64, 240), default=64)
    args = parser.parse_args()
    replay(args.reference, args.candidate, args.ticks)
