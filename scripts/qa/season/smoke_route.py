"""Independently check whether native polylines intersect the private smoke cell."""
from math import dist, isclose, isfinite
from pathlib import Path
import re

from check import require
from deck import world


def intersects(start, end, tile):
    low, high = 0., 1.
    for a, b, left, right in zip(start, end, tile, (tile[0]+1, tile[1]+1, tile[2]+1)):
        if a == b:
            if not left <= a < right:
                return False
            continue
        entry, exit_ = sorted(((left-a)/(b-a), (right-a)/(b-a)))
        low, high = max(low, entry), min(high, exit_)
    return low < high


def audit_routes(folder: Path, log: str):
    require(world(folder/"opening.timber") == world(folder/"after-route.timber"),
            "Path probe changed saved fire or entities")
    row, = re.findall(r"^SMOKE_ROUTE tile=(\d+) probes=(\d+) direct=([\d.]+) detour=([\d.]+)", log, re.M)
    index, probes = map(int, row[:2])
    require(0 < probes <= 6 and 0 <= index < 128*128*33, "Invalid smoke test")
    tile = index % 128, index // 128 % 128, index // (128*128)
    print("Smoke", tile, "candidate pairs", probes)
    for name, expected in zip(("direct", "detour"), map(float, row[2:])):
        path = [tuple(map(float, line.split(","))) for line in (folder/(name+".csv")).read_text().splitlines()]
        require(all(len(point) == 3 and all(map(isfinite, point)) for point in path), "Invalid corner")
        require(path[0] == (59.5, 66.5, 16) and path[-1] == (67.5, 52.5, 16), "Wrong endpoints")
        length = sum(dist(a, b) for a, b in zip(path, path[1:]))
        require(isclose(length, expected, abs_tol=1e-4), "Length mismatch")
        hit = any(intersects(a, b, (tile[0], tile[1], tile[2]-height))
                  for a, b in zip(path, path[1:]) for height in [0, 1])
        require(hit == (name == "direct"), "Smoke crossing mismatch")
        print(name, "length", round(length, 3), "crosses smoke", hit)
