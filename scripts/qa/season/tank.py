"""Prove a paid tank flare survives a save at the debit boundary."""
from collections import Counter
import json
from pathlib import Path
import re
import struct
import sys
import zipfile

from check import check_archive, check_player, digest, require
from midgame import SOURCE
from owned_grid import checkpoint, compare

OIL = "WildfireSunflowerOil"


def tank(entities):
    target, = (e for e in entities if e["Template"] == "LargeTank.Folktails"
               and e["Components"]["BlockObject"]["Coordinates"] == {"X": 24, "Y": 27, "Z": 9})
    return target


def prepare(source, destination):
    require(digest(source) == SOURCE, "Expected pinned midgame copy")
    with zipfile.ZipFile(source) as archive:
        data = archive.read("world.json")
        target = tank(json.loads(data)["Entities"])
        require(data.count(target["Id"].encode()) == 1, "Tank has external references")
        old = json.dumps(target, separators=(",", ":")).encode()
        require(data.count(old) == 1 and old.count(b'Badwater') == 3 and old.count(b'"Amount":1200') == 1,
                "Unexpected tank stock")
        new = old.replace(b'Badwater', OIL.encode()).replace(b'"Amount":1200', b'"Amount":1')
        with zipfile.ZipFile(destination, "x", zipfile.ZIP_DEFLATED) as result:
            for file in archive.namelist():
                result.writestr(file, data.replace(old, new) if file == "world.json" else archive.read(file))


def stock(state, count):
    target = tank(state[2].values())
    parts = target["Components"]
    goods = parts["Inventory:Stockpile"].get("Storage", {}).get("Goods", [])
    require(parts["SingleGoodAllower"]["AllowedGood"] == OIL and
            goods == ([{"Good": OIL, "Amount": count}] if count else []), "Unexpected oil inventory")
    return target["Id"]


def pulse(pending, origin):
    # Version 4 has a presence bit for each field. Only AddHeat is set.
    expected = Counter(struct.pack("<iBBB14x", origin + offset, 0, 1, 1 if offset else 2)
                       for offset in (0, 1, -1, 128, -128, 128 * 128))
    require(Counter(pending[i:i+21] for i in range(0, len(pending), 21)) == expected,
            "Expected exactly one single-unit flare from the paid cell")


def payment(opening, paid):
    owner = stock(opening, 1)
    require(stock(paid, 0) == owner, "Tank changed")
    before, after = opening[1], paid[1]

    def fuel(grid, cell):
        return grid.cells[cell * 2] & 15

    footprint = [i for i, t in enumerate(after.targets) if str(after.entities.get(t)) == owner]
    require(len(footprint) == 27, "Unexpected tank footprint")
    spent = [i for i in footprint if fuel(after, i) < fuel(before, i)]
    require(spent, "No fuel loss at debit")
    pulse(after.pending, min(spent))


def tick(state):
    return struct.unpack_from("<I", state[0][0], 20)[0]


def audit(folder, source):
    check_archive(folder)
    package = check_player(folder)
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Changed copy")
    mode = (folder / "tank").read_text()
    require(mode in ("start", "resume"), "Unknown tank trial")
    log = (folder / "game.log").read_text()
    require(log.count("TANK complete") == 1 and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    initial = ("oil", "1") if mode == "start" else ("empty", "0")
    require(re.findall(r"^STOCK_REVIEW (\w+) lines=(\d+)$", log, re.M) == [initial, ("cleared", "0")],
            "Unexpected tank warning")
    parent = folder if mode == "start" else source.parent
    if mode == "resume":
        check_archive(parent)
        require(source == parent / "paid.timber" and check_player(parent) == package, "Different player or save")
    paid = checkpoint(parent / "paid.timber")
    payment(checkpoint(parent / "opening.timber"), paid)
    end = checkpoint(folder / "end.timber")
    require(stock(end, 0) == stock(paid, 0) and tick(end) == tick(paid) + 4 and not end[1].pending,
            "Expected four steps with no further flare")
    if mode == "resume":
        compare(checkpoint(parent / "end.timber"), end, paid[2])
    print("Verified tank debit, pending heat and four-step", mode)


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
