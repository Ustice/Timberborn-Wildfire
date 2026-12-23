"""Follow fallout from a blocked street through gathering and the next plume."""
import json
from typing import NamedTuple

from check import require
from mill import stock
from mist_cloud import street_ash
from rebuild import world


class Fallout(NamedTuple):
    piles: tuple[int, ...]
    loose: int
    stored: int
    carried: int
    district: int = 0

    @property
    def road(self):
        return sum(self.piles)

    @property
    def total(self):
        # The six paths are part of the loose ash on the whole map.
        return self.loose + self.stored + self.carried + self.district


def fallout(field):
    _, entities = world(field.path)
    flags = [e for e in entities.values() if e["Template"] == "GathererFlag.Folktails"]
    require(len(flags) == 3, "Expected the same three Gatherer Flags")
    stored = sum(stock(e, "Wildfire.FertileAshOutput").get("ContaminatedAsh", 0) for e in flags)
    # A gatherer whose flag closes mid-trip returns the good to the district.
    center, = (e for e in entities.values() if e["Template"] == "DistrictCenter.Folktails")
    district = stock(center, "SimpleOutputInventory").get("ContaminatedAsh", 0)
    hands = [e["Components"].get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
             for e in entities.values()]
    carried = sum(item["Amount"] for item in hands if item.get("Good") == "ContaminatedAsh")
    loose = sum((v >> 9) & 7 for v in field.air if (v >> 12) & 7 == 5)
    return Fallout(tuple(street_ash(field.air)), loose, stored, carried, district)


def check_cleanup(start, mid, paused):
    require(start == Fallout((3,) * 6, 34, 6, 1), "Expected a full road and one returning gatherer")
    require(start.total == mid.total, "Lost or duplicated ash while the street cleared")
    if paused:
        require(mid == Fallout((3,) * 6, 34, 6, 0, 1), "Expected the interrupted delivery at the district")
    else:
        require(mid.road < start.road and mid.stored > start.stored, "No road cleanup or deposit")


def check_challenge(rows, mid, end, paused):
    require(len(rows) == 71 and all(int(r["sample"]) == int(r["completed"]) == i and
                                    int(r["revision"]) == int(rows[0]["revision"]) + i
                                    for i, r in enumerate(rows)), "Missing sweep reading")
    require([(r["smoke"], r["sources"]) for r in rows[60:63]] ==
            [("0", "0"), ("18", "6"), ("12", "0")], "Unequal smoke challenge")
    require(all(r["present"] == "True" for r in rows[60:63]), "Operator left before the challenge")

    # Sample 61 adds natural fallout. Each path with room for a second
    # deposit can catch smoke once the source marker clears at 62.
    natural = tuple(min(3, n + 1) for n in mid.piles)
    final = tuple(min(3, n + 1) for n in natural)
    require(end.piles == final and end.total - mid.total == sum(final) - mid.road,
            "Fresh fallout changed paths or went missing")
    require([int(r["ash"]) for r in rows[60:]] == [mid.road] + [sum(natural)] * 2 + [end.road] * 8,
            "Wrong natural or tower deposit")
    if not paused:
        require(final != natural, "Gathering left no room for a spray")
    check_spray(rows, natural, paused)


def check_spray(rows, natural, paused):
    # An exposed path has two charges. Only a path with space spends one.
    slots = sum((1 if n < 3 else 2) << (2 * i) for i, n in enumerate(natural))
    for i, row in enumerate(rows):
        spent = not paused and i >= 63
        require(int(row["water"]) == (0 if spent else 1), f"Wrong water debit at sample {i}")
        state = ((65 - i) << 12) | slots if spent and i < 65 else 0
        require(int(row["state"]) == state, f"Wrong droplets at sample {i}")


def check_path(trial, log, snapshots):
    # Older observers predate the path panel. The .139 prototype also
    # recorded the row, so check it whenever the trace is present.
    records = [line for line in log.splitlines() if line.startswith("MIST path=")]
    version = json.loads((trial / "steam-build.json").read_text())["mod"]
    legacy = tuple(map(int, version.split("."))) < (0, 1, 0, 140)
    if legacy and not records and not any(trial.glob("path-*.png")):
        return
    # Selected path at (27, 27, 3).
    amounts = [s.piles[1] for s in snapshots]
    require(amounts == [3, 0, 2], "Expected a full path to clear and receive new ash")
    expected = []
    for i, amount in zip((5, 58, 69), amounts):
        expected.append(f"MIST path={i} ash={amount} visible={amount > 0}")
        path = trial / f"path-{i}.png"
        require(path.is_file(), f"Missing path capture at sample {i}")
        with path.open("rb") as image:
            require(image.read(8) == b"\x89PNG\r\n\x1a\n", f"Invalid path capture at sample {i}")
    require(records == expected, "Selected path amount or visibility differs from saved ash")
