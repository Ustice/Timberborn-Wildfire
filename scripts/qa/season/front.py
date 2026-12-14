"""Audit the interrupted Warden's physical route from the spray site to treatment."""
import json
import math
import re
import sys
import zipfile
from pathlib import Path

from check import require
from delivery import apply_frame
from injury import check_response
from recovery import treatment_bed


def check_route(log, start, bed_position):
    rows = [dict(pair.split("=", 1) for pair in line.split()[1:])
            for line in log.splitlines() if line.startswith("WARDEN_ROUTE ")]
    require([int(row["elapsed"]) for row in rows] == list(range(97)), "Incomplete native route")
    steps = [int(row["step"]) for row in rows]
    require(steps[0] == start and all(b - a in (0, 1) for a, b in zip(steps, steps[1:])),
            "Missing field during walk")
    require(all(row["before"] == row["after"] == "True" and int(row["risk"]) in (0, 1)
                and int(row["flame"]) == 0 for row in rows), "Hazard on medical route")
    points = [tuple(float(row[axis]) for axis in "xyz") for row in rows]
    # This fixture's walking speed is under two tiles per native tick.
    require(all(math.dist(a, b) <= 2 for a, b in zip(points, points[1:])), "Discontinuous movement")
    jobs = [row["job"] for row in rows]
    require(jobs[0] == "WardenExecutor" and "ApplyEffectExecutor" in jobs, "Missing treatment")
    first = jobs.index("ApplyEffectExecutor")
    require("WalkInsideExecutor" in jobs[:first] and
            all(job == "ApplyEffectExecutor" for job in jobs[first:]), "Interrupted treatment")
    require(all(math.dist(point, bed_position) < .01 for point in points[first:]), "Wrong treatment site")
    print("Treatment after", first, "native ticks at fire step", steps[first], "samples", len(rows),
          "peak route endpoint risk", max(int(row["risk"]) for row in rows))
    return points[0]


def audit(folder):
    log = (folder / "game.log").read_text()
    before = check_response(log, "Applying")[0]
    start, subject = int(before["tick"]), before["id"]
    with zipfile.ZipFile(folder / "fire-637.timber") as archive:
        entities = {e["Id"]: e for e in json.loads(archive.read("world.json"))["Entities"]}
    treatment_bed(entities, subject)
    pos = entities[subject]["Components"]["Character"]["Position"]
    origin = check_route(log, start, tuple(pos[axis] for axis in "XZY"))
    target, = re.findall(rf"^SPRAY_POSITION tick={start} cell=(\d+) ", log, re.M)
    index = int(target)
    cells = [0] * (128 * 128 * 33)
    with (folder / "fire-cells.bin").open("rb") as stream:
        for tick in map(int, re.findall(r"^INCIDENT tick=(\d+) ", log, re.M)):
            apply_frame(stream, cells, tick)
            if tick == start:
                break
        else:
            raise ValueError("Missing field at interruption")
    require(cells[index] >> 13, "Spray target no longer burning")
    distance = math.dist(origin, (index % 128 + .5, index // 128 % 128 + .5, index // 16384))
    require(distance <= 2.01, "Warden away from fire")
    print(f"Interruption {distance:.2f} tiles from a burning target")


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
