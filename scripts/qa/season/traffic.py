"""Separate crossing into an existing hazard from a fire reaching a worker."""
from collections import Counter
from pathlib import Path
import sys
from typing import NamedTuple

from check import check_archive, observed_steps, require
from idle_fire import DANGER


def require_paths(entities, tiles):
    paths = set()
    for entity in entities:
        if entity["Template"] == "Path":
            c = entity["Components"]["BlockObject"]["Coordinates"]
            paths.add((c["X"], c["Y"], c["Z"]))
    missing = set(tiles) - paths
    require(not missing, f"Missing street tiles {sorted(missing)}")


def logs_in_transit(entities, site):
    """Only logs actually carried with a matching reservation count."""
    moving = 0
    for e in entities.values():
        c = e["Components"]
        goods = c.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if goods.get("Good") != "Log":
            continue
        order = c.get("GoodReserver", {}).get("CapacityReservation", {})
        if order.get("Inventory") == site["Id"] + ":ConstructionSite" and order.get("GoodAmount") == goods:
            moving += goods["Amount"]
    return moving


def windows(rows, direction):
    """Possible starts after dosing at one tile per step, separate from observed trips."""
    width = len(rows[0])
    travel = range(width) if direction == 1 else range(width - 1, -1, -1)
    return sum(all(rows[t + dt][tile] < 2 for dt, tile in enumerate(travel))
               for t in range(1, len(rows) - width + 1))


def street_spans(positions, road):
    """Count aligned samples spanning the road, even when some tiles were skipped."""
    lo, row = road[0].split(",", 1)
    lo = int(lo)
    hi = lo + len(road) - 1
    east = west = 0
    runs = {}
    for actor, tile in positions:
        x, _, axis = tile.partition(",")
        if axis != row:
            runs.pop(actor, None)
            continue
        x = int(x)
        start, last = runs.get(actor, (x, x))
        if (last - start) * (x - last) < 0:
            start = last
        # Require an actual interior observation. A leap between the two
        # endpoints alone cannot establish that the beaver entered the road.
        if lo < last < hi:
            east += start <= lo and x >= hi
            west += start >= hi and x <= lo
        runs[actor] = start, x
    return dict(east=east, west=west)


def street_passages(lines, ticks, road, outlet=()):
    """Count full trips on an eastbound sequence of tiles using audited traffic rows."""
    require(ticks and ticks == list(range(ticks[0], ticks[-1]+1)), "Missing traffic ticks")
    result = dict(east=0, west=0, roadSamples=0, roadExposed=0)
    if outlet:
        result.update(outletSamples=0, outletExposed=0)
    west = road[::-1]
    seen = set()
    paths = {}
    positions = []
    for line in lines:
        tick, actor, tile, site, *_ = line.split("\t")
        if not ticks[0] <= int(tick) <= ticks[-1]:
            continue
        seen.add(int(tick))
        positions.append((actor, tile))
        smoke = site in ("Smoke", "TaintedSmoke")
        if tile in outlet:
            result["outletSamples"] += 1
            result["outletExposed"] += smoke
        if tile not in road:
            paths.pop(actor, None)
            continue
        result["roadSamples"] += 1
        result["roadExposed"] += smoke
        path = paths.get(actor, ())
        if path and path[-1] == tile:
            continue
        path = paths[actor] = (*path, tile)[-len(road):]
        if path == road:
            result["east"] += 1
        elif path == west:
            result["west"] += 1
    require(seen == set(ticks), "Traffic missing during dosing")
    result["spans"] = street_spans(positions, road)
    return result


class Reading(NamedTuple):
    tile: str
    site: str
    prior: str
    end: str
    behavior: str
    action: str


def read_probes(lines, ticks, size):
    probes = {}
    limits = {"BlockedEnd": (0, 0), "OffMesh": (0, 0), "Direct": (1, 1), "Bend": (3, 17), "NoBypass": (1, 17)}
    for line in lines:
        tick, actor, tile, result, queries = line.split("\t")
        key = int(tick), int(actor)
        require(ticks[0] <= key[0] <= ticks[-1] and 0 <= key[1] < size and key not in probes,
                "Invalid bypass sample")
        require(result in limits and limits[result][0] <= int(queries) <= limits[result][1],
                "Invalid bypass outcome or path query count")
        probes[key] = tile, result
    return probes


def approach(probes, tick, actor, row):
    # Match the path just before entry, never a replacement launched after exposure.
    probe = probes.get((tick - 1, actor))
    if not probe:
        return "NoSample"
    tile, result = probe
    return result if tile == row.tile else "DifferentTile"


def report(lines, ticks, bypass=None):
    require(ticks and ticks == list(range(ticks[0], ticks[-1]+1)), "Incomplete fire clock")
    readings = Counter()
    entries = Counter()
    exposed, crossed = set(), set()
    require(len(lines) and len(lines) % len(ticks) == 0, "Incomplete traffic trace")
    size = len(lines) // len(ticks)
    probes = read_probes(bypass, ticks, size) if bypass is not None else None
    outcomes = Counter()
    last = [None] * size
    states = DANGER | {"Clear", "Outside", "-"}
    sites = DANGER | {"Clear", "Outside", "Absent"}
    for j, line in enumerate(lines):
        frame, index = divmod(j, size)
        tick, actor, *fields = line.split("\t")
        require(int(tick) == ticks[frame] and int(actor) == index, "Wrong traffic clock or roster")
        row = Reading(*fields)
        require(row.site in sites and row.prior in states and row.end in states,
                "Unknown traffic hazard")
        before = last[index]
        if before and before.tile == row.tile and row.tile != "-":
            require(before.site == row.prior, "Wrong prior reading for unchanged tile")
        last[index] = row
        if row.site not in DANGER:
            continue
        readings[row.site] += 1
        exposed.add(index)
        # Require two outdoor samples. Coming through a door, remaining
        # exposed and the fire reaching a stationary beaver are distinct.
        if not before or before.site != "Clear" or before.tile == row.tile or row.prior not in DANGER:
            continue
        if probes is not None:
            outcomes[approach(probes, int(tick), index, row)] += 1
        crossed.add(index)
        entries[row.prior, row.site, row.end, row.behavior, row.action] += 1
    print(size, "residents over", len(ticks), "steps,", len(exposed), "exposed", readings)
    print(len(crossed), "entered previously hazardous tiles from safety,", sum(entries.values()), "entries")
    for key, count in entries.most_common():
        print(count, *key)
    if probes is not None:
        print("One step before entry", dict(outcomes))
    return readings, entries


def audit(folder):
    check_archive(folder)
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Settlement trial failed")
    steps = observed_steps(folder, log)
    probe = (folder / "traffic").read_text() == "bypass"
    lines = (folder / "traffic.tsv").read_text().splitlines()
    report(lines, [tick for _, tick in steps],
           (folder / "bypass.tsv").read_text().splitlines() if probe else None)
    return lines


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
