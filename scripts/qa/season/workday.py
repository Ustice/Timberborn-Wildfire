"""Break the normal Folktails midgame replay into wall intervals by shift."""
import argparse
import math
import statistics
from collections import defaultdict
from pathlib import Path

from check import require
from frames import intervals
from midgame import audit


def windows(rows):
    # The pinned save begins 351 ticks into day 452. The next shift starts at
    # day 453 tick zero, with 32 native ticks per hour and 16 hours of work.
    groups = defaultdict(list)
    tick = 0
    for row in rows:
        tick += row.steps
        if row.capture or row.steps != 1:
            continue
        groups["all"].append(row)
        elapsed = (tick * 5 + 2) // 3 - (768 - 351)
        if -32 <= elapsed < 0:
            groups["before"].append(row)
        elif 0 <= elapsed < 64:
            groups["wake"].append(row)
        elif 64 <= elapsed < 512:
            groups["work"].append(row)
        elif elapsed >= 512:
            groups["night"].append(row)
    require(tick == 711, "Expected the normal midgame replay")
    return groups


def summary(group):
    ms = sorted(row.ms for row in group)
    require(ms, "Empty interval group")
    return [len(ms), round(statistics.median(ms), 2), round(ms[math.ceil(.95 * len(ms)) - 1], 2),
            sum(value >= 100 for value in ms)]


def report(folder):
    _, _, pace = audit(folder)
    require(pace == 1, "Expected normal speed")
    log = (folder / "game.log").read_text()
    quiet = folder / "dispatch.tsv"
    rows = intervals((folder / "frames.tsv").read_text(), log, 0, 711,
                     quiet=quiet.read_text() if quiet.exists() else None)
    records = [s for s in log.splitlines() if s.startswith("wildfire_")]
    print("Wildfire lines", len(records), "message bytes", sum(len(s.encode()) for s in records))
    print("Sample group, count, median ms, p95 ms, count >=100 ms")
    for name, group in windows(rows).items():
        print(name, *summary(group))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    report(parser.parse_args().trial)
