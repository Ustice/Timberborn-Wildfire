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


def audit_air(log, mode, count):
    rows = [tuple(map(int, row)) for row in re.findall(r"^FARM_AIR (\d+) (\d+) (\d+)$", log, re.M)]
    require([s for s, _, _ in rows] == list(range(1, count + 1)), "Missing air samples")
    density = {"delivery": 0, "light": 2}.get(mode, 3)
    for s, cell, packed in rows:
        if mode == "barrier":
            density = 3 if 8 <= s <= 14 else 0
        x = 64
        if ((mode in ("drift", "sweep") and s < 8) or (mode == "drift" and s > 11)
                or (mode == "drift-resume" and s > 1)):
            x = 65
        if mode == "sweep" and s >= 10:
            x = 63
        require(cell == x + 128*60 + 128*128*17 and packed == density << 3, "Unexpected smoke schedule")
    # Only traveled segments count. Walker can publish and reject an unsafe
    # path before the actor takes a single step along it.
    points = timed_walk(log)
    for (_, a), (s, b) in zip(points, points[1:]):
        if dist(a, b) < .00001:
            continue
        require(1 <= s <= count, "Walk outside observed air")
        _, cell, packed = rows[s-1]
        if packed >= (3 << 3):
            xs = range(58, 71) if mode == "barrier" else [cell % 128]
            require(not any(intersects(a, b, (x, 60, 16)) for x in xs), f"Entered dense smoke on step {s}")


def audit_walk(folder, log, mode):
    count, = re.findall(r"^FARMER delivered mode=" + mode + r" observations=(\d+)", log, re.M)
    require(int(count) > 0, "Delivery did not observe the field")
    if mode in ("drift", "drift-resume", "sweep", "light", "barrier") or "FARM_AIR " in log:
        audit_air(log.partition("FARMER delivered ")[0], mode, int(count))
    lines = (folder/"walk.csv").read_text().splitlines()
    require(lines == re.findall(r"^FARMER ([0-9.,]+)$", log, re.M), "Incomplete walk trace")
    path = [tuple(map(float, line.split(",")[1:])) for line in lines]
    require(len(path) > 1 and all(len(p) == 3 and all(map(isfinite, p)) for p in path), "Unexpected walk")
    # A game tick can cover more than one tile. Check the installed routes
    # between position samples as well as the individual observations.
    walked = trace_walk(log)
    require(dist(walked[0], path[0]) < .001 and dist(walked[-1], path[-1]) < .001, "Incomplete route")
    # The farmhouse interior has a slightly raised standing point.
    for x, y, z in walked:
        inside = mode == "barrier" and 62 <= x < 64 and 71 <= y < 73 and 16 <= z < 17
        require(z == 16 or inside, "Left the expected walking level")
    hit = any(intersects(a, b, (64, 60, 16)) for a, b in zip(walked, walked[1:]))
    require(hit == (mode in ("delivery", "light", "sweep", "barrier")), "Unexpected exposure")
    print(mode, "positions", len(path), "distance", round(sum(dist(a, b) for a, b in zip(walked, walked[1:])), 3),
          "crosses test cell", hit)


def trace_walk(log):
    return [point for _, point in timed_walk(log)]


def timed_walk(log):
    # Ignore the old pickup path retained by Walker before the first loaded sample.
    walked = []
    step = 0
    segments = []
    for kind, data in re.findall(r"^(FARMER|FARM_PATH|FARM_AIR) ([0-9., ]+)$", log, re.M):
        if kind == "FARM_AIR":
            step = int(data.split()[0])
            continue
        if kind == "FARM_PATH":
            if not walked:
                continue
            points = [tuple(map(float, point.split(","))) for point in data.split()]
            pos = points[0]
        else:
            pos = tuple(map(float, data.split(",")[1:]))
        if walked and dist(walked[-1][1], pos) >= .001:
            for i, (a, b) in enumerate(zip(segments, segments[1:])):
                if dist(a, pos) + dist(pos, b) - dist(a, b) < .0001:
                    walked.extend((step, point) for point in segments[1:i+1])
                    segments = [pos, *segments[i+1:]]
                    break
            else:
                raise ValueError(f"Position {pos} off installed route {segments}")
        walked.append((step, pos))
        if kind == "FARM_PATH":
            segments = points
    return walked


def audit_plans(log, mode):
    plans = re.findall(r"^FARM_PLAN (\d+) (\w+) (\d+) ([\d.]+)$", log, re.M)
    first_turn = [(7, "direct"), (8, "bypass")]
    expected = {
        "delivery": [(7, "direct")],
        "light": [(7, "direct")],
        "drift": first_turn,
        "sweep": first_turn + [(10, "bypass")],
        "drift-resume": [(1, "bypass")],
    }
    require([(int(s), route) for s, route, _, _ in plans] == expected[mode], "Unexpected routing decisions")
    for _, route, calls, ms in plans:
        # One direct search, an optional nearby bend, then six pairs of three legs.
        require(0 < int(calls) <= (1 if route == "direct" else 21), "Unbounded path search")
        require(isfinite(float(ms)), "Invalid timer")
    print(mode, "planning queries", [int(row[2]) for row in plans])


def compare_deliveries(clear, smoke, resume, *controls):
    from check import digest
    from crop import check_day, sample
    trials = [(clear, "delivery"), (smoke, "detour"), (resume, "resume")]
    if controls:
        light, sweep = controls
        trials = [(clear, "delivery"), (light, "light"), (sweep, "sweep"),
                  (smoke, "drift"), (resume, "drift-resume")]
    folders = [folder for folder, _ in trials]
    for part in ("probe/ComputeShaders/wildfire_compute_mac", "probe/Scripts/Wildfire.Core.dll",
                 "probe/Scripts/Wildfire.Timberborn.dll"):
        require(len({digest(folder/part) for folder in folders}) == 1, "Build changed")
    def source(folder):
        return folder/"copy"/(folder.name+".timber")
    require(len({digest(source(f)) for f in folders[:-1]}) == 1, "Different starting copies")
    require(digest(source(resume)) == digest(smoke/"crossing.timber"), "Wrong restart")
    for folder, mode in trials:
        require((folder/"crop").read_text() == mode, "Wrong trial")
        check_day(folder, source(folder))
        if controls:
            audit_plans((folder/"game.log").read_text(), mode)
    workers = [sample(folder/"satchel.timber")[-1][0]["Id"] for folder in folders]
    require(len(set(workers)) == 1, "Carrier changed")
    applied = [sample(folder/"applied.timber") for folder in folders]
    require(len({r.tick for _, _, r, *_ in applied}) == 1, "Different application steps")
    require(all(plant == applied[0][1] for _, plant, *_ in applied), "Different plants or growth")
    print("Same carrier, delivery step and plant growth", [r.time for _, _, r, *_ in applied])


if __name__ == "__main__":
    import sys
    compare_deliveries(*map(Path, sys.argv[1:]))
