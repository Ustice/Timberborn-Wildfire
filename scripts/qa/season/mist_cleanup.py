"""Follow fallout from a blocked street through gathering and the next plume."""
import json
from itertools import pairwise
from typing import NamedTuple

from ash_balance import stock as ash_stock
from check import require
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


def check_return(worker, flags):
    job = worker.get("Wildfire.AshHarvestExecutor", {})
    target = job.get("Workplace")
    require(job.get("Phase") == 4 and job.get("AshContamination") == 5 and target in flags,
            "Expected a gatherer returning grade-five ash to a flag")
    seat = worker.get("GoodReserver", {}).get("CapacityReservation", {})
    require(seat.get("Inventory") == target + ":Wildfire.FertileAshOutput" and
            seat.get("GoodAmount") == {"Good": "ContaminatedAsh", "Amount": 1},
            "Missing reservation at the returning gatherer's flag")


def saved_goods(entities, *, paused):
    flags = {k: e for k, e in entities.items() if e["Template"] == "GathererFlag.Folktails"}
    require(len(flags) == 3 and all(e["Components"].get("PausableBuilding", {}).get("Paused", False) == paused
                                    for e in flags.values()), "Wrong Gatherer Flag pause state")
    center, = (k for k, e in entities.items() if e["Template"] == "DistrictCenter.Folktails")
    stored = carried = district = 0
    seen = set()
    for owner, _, component, good, amount in ash_stock(entities):
        if good != "ContaminatedAsh":
            continue
        require((owner, component) not in seen and amount > 0, "Duplicate or invalid ash entry")
        seen.add((owner, component))
        if owner in flags and component == "Inventory:Wildfire.FertileAshOutput":
            stored += amount
        elif owner == center and component == "Inventory:SimpleOutputInventory":
            # A gatherer whose flag closes mid-trip returns the good to the district.
            district += amount
        elif component == "GoodCarrier":
            require(amount == 1, "Wrong gatherer load")
            check_return(entities[owner]["Components"], flags)
            carried += amount
        else:
            raise ValueError("Unexpected contaminated ash outside the flags and district")
    return stored, carried, district


def fallout(field, *, paused):
    _, entities = world(field.path)
    stored, carried, district = saved_goods(entities, paused=paused)
    loose = 0
    for word in field.air:
        amount = (word >> 9) & 7
        grade = (word >> 12) & 7
        if amount and grade:
            require(grade == 5, "Wrong contamination in loose ash")
            loose += amount
    return Fallout(tuple(street_ash(field.air)), loose, stored, carried, district)


def check_cleanup(start, mid, paused):
    require(start == Fallout((3,) * 6, 34, 6, 1), "Expected a full road and one returning gatherer")
    require(start.total == mid.total, "Lost or duplicated ash while the street cleared")
    if paused:
        require(mid == Fallout((3,) * 6, 34, 6, 0, 1), "Expected the interrupted delivery at the district")
    else:
        require(mid.road < start.road and mid.stored > start.stored, "No road cleanup or deposit")


def check_plume(rows):
    # Six grade-five plumes lose a band per step. At 63 each surviving
    # column has just one band, so its hazard must account for one unit.
    for i, row in enumerate(rows):
        risks = row["road"].split(",")
        require(len(risks) == 6 and set(risks) <= {"0", "3"}, f"Invalid path hazards at sample {i}")
        smoke = int(row["smoke"])
        if i == 63:
            require(smoke == risks.count("3"), "Remaining smoke disagrees with hazardous paths")
        else:
            expected = {61: 18, 62: 12}.get(i, 0)
            require(smoke == expected and risks.count("3") == (6 if expected else 0),
                    f"Unequal smoke challenge at sample {i}")
        require(int(row["foot"]) == 0 and int(row["sources"]) == (6 if i == 61 else 0),
                f"Unexpected ground smoke or sources at sample {i}")


def check_challenge(rows, mid, end, paused):
    require(len(rows) == 71 and all(int(r["sample"]) == int(r["completed"]) == i and
                                    int(r["revision"]) == int(rows[0]["revision"]) + i
                                    for i, r in enumerate(rows)), "Missing sweep reading")
    check_plume(rows)
    amounts = [int(row["ash"]) for row in rows]
    require(all(a >= b for a, b in pairwise(amounts[:61])), "Street ash increased before the plume")
    require(all(r["present"] == "True" for r in rows[60:63]), "Operator left before the challenge")

    # Sample 61 adds natural fallout. Each path with room for a second
    # deposit can catch smoke once the source marker clears at 62.
    natural = tuple(min(3, n + 1) for n in mid.piles)
    final = tuple(min(3, n + 1) for n in natural)
    require(end.piles == final and end.total - mid.total == sum(final) - mid.road,
            "Fresh fallout changed paths or went missing")
    require(amounts[60:] == [mid.road] + [sum(natural)] * 2 + [end.road] * 8,
            "Wrong natural or tower deposit")
    if paused:
        require(end == mid, "Interrupted delivery or full street changed after the plume")
    else:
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
