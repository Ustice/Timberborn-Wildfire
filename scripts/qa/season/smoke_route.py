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


def audit_walk(folder, log, mode):
    count, = re.findall(r"^FARMER delivered mode=" + mode + r" observations=(\d+)", log, re.M)
    require(int(count) > 0, "Delivery did not observe the field")
    lines = (folder/"walk.csv").read_text().splitlines()
    require(lines == re.findall(r"^FARMER ([0-9.,]+)$", log, re.M), "Incomplete walk trace")
    path = [tuple(map(float, line.split(",")[1:])) for line in lines]
    require(len(path) > 1 and all(len(p) == 3 and p[2] == 16 for p in path), "Unexpected walk")
    # A game tick can cover more than one tile. Check the installed routes
    # between position samples as well as the individual observations.
    walked = trace_walk(log)
    require(dist(walked[0], path[0]) < .001 and dist(walked[-1], path[-1]) < .001, "Incomplete route")
    hit = any(intersects(a, b, (64, 60, 16)) for a, b in zip(walked, walked[1:]))
    require(hit == (mode in ("delivery", "light")), "Unexpected exposure")
    print(mode, "positions", len(path), "distance", round(sum(dist(a, b) for a, b in zip(walked, walked[1:])), 3),
          "crosses test cell", hit)


def trace_walk(log):
    # Ignore the old pickup path retained by Walker before the first loaded sample.
    walked = []
    segments = []
    for kind, data in re.findall(r"^(FARMER|FARM_PATH) ([0-9., ]+)$", log, re.M):
        if kind == "FARM_PATH":
            if not walked:
                continue
            points = [tuple(map(float, point.split(","))) for point in data.split()]
            pos = points[0]
        else:
            pos = tuple(map(float, data.split(",")[1:]))
        if walked and dist(walked[-1], pos) >= .001:
            for i, (a, b) in enumerate(zip(segments, segments[1:])):
                if dist(a, pos) + dist(pos, b) - dist(a, b) < .0001:
                    walked.extend(segments[1:i+1])
                    segments = [pos, *segments[i+1:]]
                    break
            else:
                raise ValueError(f"Position {pos} off installed route {segments}")
        walked.append(pos)
        if kind == "FARM_PATH":
            segments = points
    return walked


def compare_deliveries(clear, smoke, resume):
    from check import digest
    from crop import check_day, sample
    for part in ("probe/ComputeShaders/wildfire_compute_mac", "probe/Scripts/Wildfire.Core.dll",
                 "probe/Scripts/Wildfire.Timberborn.dll"):
        require(len({digest(folder/part) for folder in (clear, smoke, resume)}) == 1, "Build changed")
    def source(folder):
        return folder/"copy"/(folder.name+".timber")
    require(digest(source(clear)) == digest(source(smoke)), "Different starting copies")
    require(digest(source(resume)) == digest(smoke/"crossing.timber"), "Wrong restart")
    for folder, mode in zip((clear, smoke, resume), ("delivery", "detour", "resume")):
        require((folder/"crop").read_text() == mode, "Wrong trial")
        check_day(folder, source(folder))
    workers = [sample(folder/"satchel.timber")[-1][0]["Id"] for folder in (clear, smoke, resume)]
    require(len(set(workers)) == 1, "Carrier changed")
    applied = [sample(folder/"applied.timber") for folder in (clear, smoke, resume)]
    require(len({r.tick for _, _, r, *_ in applied}) == 1, "Different application steps")
    require(all(plant == applied[0][1] for _, plant, *_ in applied), "Different plants or growth")
    print("Same carrier, delivery step and plant growth", [r.time for _, _, r, *_ in applied])


if __name__ == "__main__":
    import sys
    compare_deliveries(*map(Path, sys.argv[1:]))
