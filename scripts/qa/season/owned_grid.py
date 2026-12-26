"""Compare physical fields and live owners across replays of the held-wind factory."""
import argparse
import base64
from collections import Counter
from dataclasses import dataclass
import json
from pathlib import Path
import struct
import uuid
import zipfile

from check import check_archive, require


@dataclass
class Grid:
    cells: bytes
    air: bytes
    companion: bytes
    targets: tuple
    slots: bytes
    pending: bytes
    entities: dict


def end_of_change(raw, pos, ignition):
    """Follow the optional fields in TimberbornOwnedMaterialCodec.WriteChange."""
    pos += 4  # cell
    for width in (2,) + (1,) * 15:
        require(pos < len(raw) and raw[pos] in (0, 1), "Invalid presence bit")
        pos += 1 + width * raw[pos]
    if ignition:
        require(pos < len(raw) and raw[pos] in (0, 1), "Invalid ignition bit")
        pos += 1
    require(pos <= len(raw), "Truncated change")
    return pos


def read_grid(raw, *, side=128):
    envelope, version, w, h, d = struct.unpack_from("<5I", raw)
    require(envelope in (4, 260) and (version, w, h, d) == (1, side, side, 33), "Unexpected grid")
    count = w * h * d
    pos = 100

    def read():
        nonlocal pos
        value, = struct.unpack_from("<I", raw, pos)
        pos += 4
        return value

    def plane(width):
        nonlocal pos
        require(read() == count, "Incomplete grid plane")
        pos += count * width
        return raw[pos-count*width:pos]

    cells, air, companion = plane(2), plane(4), plane(4)
    targets = struct.unpack(f"<{count}I", plane(4))
    slots = plane(4)
    read()  # last attempt token
    for width in (8, 24):  # known material identities, archived cells
        n = read()
        pos += n * width
    n = read()
    start = pos
    for _ in range(n):
        pos = end_of_change(raw, pos, envelope == 260)
    pending = raw[start:pos]
    version = read()
    require(version in (1, 2), "Unknown bindings version")
    limit = read()
    entities = {}
    for _ in range(read()):
        identity = uuid.UUID(bytes_le=raw[pos:pos + 16])
        pos += 16
        target = read()
        require(0 < target < limit and target not in entities, "Invalid binding")
        entities[target] = identity
        read()  # next slot
        n = read()
        pos += n * (20 if version == 2 else 16)
    require(pos <= len(raw) and len(set(entities.values())) == len(entities), "Invalid owner table")
    return Grid(cells, air, companion, targets, slots, pending, entities)


def checkpoint(path):
    with zipfile.ZipFile(path) as archive:
        world = json.loads(archive.read("world.json"))
    return world_grid(world, side=128)


def world_grid(world, *, side):
    state = world["Singletons"]
    runtime = state["WildfireRuntime"]
    raw = base64.b64decode(runtime["Snapshot"].splitlines()[1].split("\t")[1], validate=True)
    key = (raw[:100], runtime["FirePhaseTicks"], state["WindService"])
    return key, read_grid(raw, side=side), {uuid.UUID(e["Id"]): e for e in world["Entities"]}


def new_owner(entity):
    require(entity["Template"] in {"RecoveredGoodStack", "Wheat", "Oak"}, "Unexpected new owner")
    parts = entity["Components"]
    stock = sorted((name, item["Good"], item["Amount"]) for name, part in parts.items()
                   if name.startswith("Inventory") for item in part.get("Storage", {}).get("Goods", []))
    return entity["Template"], parts["BlockObject"]["Coordinates"], stock


def compare(before, after, original):
    key, a, old = before
    current, b, new = after
    require(key == current, "Clock, parameters or weather diverged")
    for field in ("cells", "air", "companion", "slots", "pending"):
        require(getattr(a, field) == getattr(b, field), "Changed " + field)
    # IDs are local to one save. Check every pairing, even when a numeric
    # target happens to be identical in the two runs.
    pairs = Counter(zip(a.targets, b.targets, strict=True))
    require(len(pairs) == len(set(a.targets)) == len(set(b.targets)), "Split or merged target")
    changes = Counter()
    for (x, y), count in pairs.items():
        if x == y == 0:
            continue
        require(x in a.entities and y in b.entities, "Missing owner")
        left, right = a.entities[x], b.entities[y]
        if x != y:
            changes["renumbered cells"] += count
        if left != right:
            require(left not in original and right not in original and left not in new and right not in old,
                    "Original owner replaced or existing target reassigned")
            require(new_owner(old[left]) == new_owner(new[right]), "New owner, placement or goods changed")
            changes[old[left]["Template"]] += 1
    return changes


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folders", nargs=2, type=Path)
    args = parser.parse_args()
    for folder in args.folders:
        check_archive(folder)
        require((folder / "factory").read_text() == "hold", "Expected held wind")
    original = set()
    for step in (0, 1, 3, 6, 12, 24, 48):
        filename = f"factory-{step}.timber" if step else "opening.timber"
        first, second = (checkpoint(folder / filename) for folder in args.folders)
        if step == 0:
            for _, grid, entities in (first, second):
                original.update(entities)
                original.update(grid.entities.values())
        print(step, dict(compare(first, second, original)))
