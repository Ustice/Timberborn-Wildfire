"""Separate crossing into an existing hazard from a fire reaching a worker."""
from collections import Counter
from pathlib import Path
import sys
from typing import NamedTuple

from check import check_archive, observed_steps, require
from idle_fire import DANGER


class Reading(NamedTuple):
    tile: str
    site: str
    prior: str
    end: str
    behavior: str
    action: str


def report(lines, ticks):
    require(ticks and ticks == list(range(ticks[0], ticks[-1]+1)), "Incomplete fire clock")
    readings = Counter()
    entries = Counter()
    exposed, crossed = set(), set()
    require(len(lines) and len(lines) % len(ticks) == 0, "Incomplete traffic trace")
    size = len(lines) // len(ticks)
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
        crossed.add(index)
        entries[row.prior, row.site, row.end, row.behavior, row.action] += 1
    print(size, "residents over", len(ticks), "steps,", len(exposed), "exposed", readings)
    print(len(crossed), "entered previously hazardous tiles from safety,", sum(entries.values()), "entries")
    for key, count in entries.most_common():
        print(count, *key)
    return readings, entries


def audit(folder):
    check_archive(folder)
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Settlement trial failed")
    steps = observed_steps(folder, log)
    report((folder / "traffic.tsv").read_text().splitlines(), [tick for _, tick in steps])


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
