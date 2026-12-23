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


def street_exposure(lines, ticks, tiles, risks, *, opening=None):
    """Reconcile every outdoor hazard sample with the independent street survey."""
    require(ticks and len(ticks) == len(risks) and all(len(row) == len(tiles) for row in risks),
            "Missing street readings")
    danger = {(tick, tile): value >= 2 for tick, row in zip(ticks, risks) for tile, value in zip(tiles, row)}
    if opening is not None:
        require(len(opening) == len(tiles), "Incomplete opening street survey")
        danger.update({(ticks[0] - 1, tile): value >= 2 for tile, value in zip(tiles, opening)})
    last = {}
    exposed = set()
    existing = new = recovered = 0
    same_tile = continuing = unknown = 0
    for line in lines:
        tick, actor, tile, site, prior, *_ = line.split("\t")
        tick = int(tick)
        before = last.get(actor)
        last[actor] = tile, site
        if (tick, tile) not in danger:
            continue
        require((site in DANGER) == danger[tick, tile], "Traffic disagrees with street hazard")
        if tick < ticks[0]:  # Check the opening survey without counting it.
            continue
        previous = danger.get((tick - 1, tile))
        if previous is not None:
            require(prior == "-" or (prior in DANGER) == previous, "Traffic disagrees with prior street hazard")
        if site not in DANGER:
            continue
        exposed.add(actor)
        # Only a move from a clear tile counts as an entry. A worker can
        # also stay on the same tile as a plume reaches it.
        if previous is None or not before or before[1] in ("Absent", "Outside"):
            unknown += 1
        elif before[1] in DANGER:
            continuing += 1
        elif before[0] == tile:
            same_tile += 1
        elif previous:
            existing += 1
            recovered += prior == "-"
        else:
            new += 1
    return (dict(existing=existing, new=new, recovered=recovered),
            dict(residents=len(exposed), sameTile=same_tile, continuing=continuing, unknown=unknown))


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


def report(lines, ticks, bypass=None, *, complete=False):
    require(ticks and ticks == list(range(ticks[0], ticks[-1]+1)), "Incomplete fire clock")
    readings = Counter()
    entries = Counter()
    exposed, crossed = set(), set()
    require(len(lines) and len(lines) % len(ticks) == 0, "Incomplete traffic trace")
    size = len(lines) // len(ticks)
    probes = read_probes(bypass, ticks, size) if bypass is not None else None
    outcomes = Counter()
    unknown = 0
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
        if complete:
            require((row.prior == "-") == (frame == 0 or row.site == "Absent"),
                    "Missing or unexpected previous field sample")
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
        if not before or before.site != "Clear" or before.tile == row.tile:
            continue
        if row.prior not in DANGER:
            unknown += row.prior == "-"
            continue
        if probes is not None:
            outcomes[approach(probes, int(tick), index, row)] += 1
        crossed.add(index)
        entries[row.prior, row.site, row.end, row.behavior, row.action] += 1
    print(size, "residents over", len(ticks), "steps,", len(exposed), "exposed", readings)
    print(len(crossed), "entered previously hazardous tiles from safety,", sum(entries.values()), "entries")
    if unknown:
        print("Moves into danger with no earlier reading at the destination", unknown)
    for key, count in entries.most_common():
        print(count, *key)
    if probes is not None:
        print("One step before entry", dict(outcomes))
    return readings, entries


def audit(folder, *, complete=False):
    check_archive(folder)
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Settlement trial failed")
    steps = observed_steps(folder, log)
    probe = (folder / "traffic").read_text() == "bypass"
    lines = (folder / "traffic.tsv").read_text().splitlines()
    report(lines, [tick for _, tick in steps],
           (folder / "bypass.tsv").read_text().splitlines() if probe else None, complete=complete)
    return lines


if __name__ == "__main__":
    audit(Path(sys.argv[1]), complete="--complete" in sys.argv[2:])
