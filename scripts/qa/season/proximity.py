"""Compare same-level neighborhood alarms with occupied flame cells in saved checkpoints."""
import argparse
import math
from collections import Counter
from pathlib import Path

from check import Reading, check_archive, require, tick_samples


def classify(cells, size, position):
    # Native Character.Position uses world Y for height. Match the adapter's floor,
    # then test the two occupied cells used by WalkHazards.
    require(position is not None, "Missing resident position")
    x, y, z = (math.floor(position[axis]) for axis in "XZY")
    stride = size * size
    depth = len(cells) // stride
    require(0 <= x < size and 0 <= y < size and 0 <= z < depth, "Resident outside field")
    foot = x + size * y + stride * z
    nearby = sum(bool(cells[u + size * v + stride * z] >> 13)
                 for u in range(max(x - 1, 0), min(x + 2, size))
                 for v in range(max(y - 1, 0), min(y + 2, size)))
    feet = bool(cells[foot] >> 13)
    head = z + 1 < depth and bool(cells[foot + stride] >> 13)
    return Counter(residents=1, pairs=nearby, feet=int(feet), head=int(head),
                   nearby_only=int(nearby > 0 and not (feet or head)),
                   direct=int(feet or head), missed=int(head and not nearby))


def positions(residents, row):
    # Old traces walked the entity registry including bodies awaiting removal.
    living_only = row.get("living_only", "false")
    require(living_only in ("true", "false"), "Invalid resident selection")
    for resident in residents:
        if living_only == "true":
            require(type(resident.get("Alive")) is bool, "Missing resident life state")
            if not resident["Alive"]:
                continue
        yield resident.get("Position")


def audit(folder, size):
    check_archive(folder)
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "beaver_field_behavior_dispatch_failed" not in log,
            "Failed trial or resident delivery")
    files = sorted(folder.glob("fire-*.timber"), key=lambda path: int(path.stem[5:]))
    require(files, "No incident checkpoints")
    totals = Counter()
    for file in files:
        state = Reading(file, size)
        tick = state.tick
        require(file.stem == f"fire-{tick}", "Checkpoint tick mismatch")
        row, = tick_samples(log, "wildfire_timberborn_beaver_field_exposure_sampled", tick - 1, tick)
        require(row["available"] == "true" and row["skipped_bounded_sampling"] ==
                row["skipped_no_position_api"] == "0", "Incomplete native reading")
        counts = Counter()
        for point in positions(state.residents, row):
            counts.update(classify(state.cells, size, point))
        require(counts["residents"] > 0 and counts["residents"] == int(row["sampled_beavers"]),
                "Population mismatch")
        require(counts["pairs"] == int(row["burn_cells"]), f"Neighborhood mismatch at step {tick}")
        if counts["pairs"] or counts["direct"]:
            print(tick, dict(counts))
        totals.update(counts)
    print(len(files), "saved checkpoints", dict(totals))
    return totals


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("--size", type=int, default=128)
    args = parser.parse_args()
    audit(args.trial, args.size)
