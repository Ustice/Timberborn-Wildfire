"""Summarize off-duty exposure without recording resident names or identifiers."""
import re
import sys
from collections import defaultdict
from pathlib import Path

from check import check_archive, observed_steps, require


def audit(folder):
    check_archive(folder)
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log and "idle routing unavailable" not in log,
            "Idle fire replay failed")
    steps = observed_steps(folder, log)
    require(len(steps) >= 80 and [t for _, t in steps] == list(range(steps[0][1], steps[-1][1]+1)),
            "Incomplete fire clock")
    residents = defaultdict(list)
    for age, index, safe, behavior, action in re.findall(
            r"^IDLE_FIRE age=(\d+) n=(\d+) safe=(True|False) pos=.*? behavior=(\w+) action=(\w+)$", log, re.M):
        residents[int(index)].append((int(age), safe == "True", behavior, action))
    require(residents, "No exposed residents")
    for index, rows in residents.items():
        require(rows[0][:3] == (0, False, "WanderRootBehavior") and rows[-1][0] >= 80, "Bad checkpoints")
        first = next((age for age, safe, *_ in rows if safe), None)
        returns = [age for age, safe, *_ in rows if not safe and first is not None and age > first]
        waits = [age for age, safe, _, act in rows if age and not safe and act == "WaitExecutor"]
        print(index, "samples", len(rows), "first safe", first, "unsafe after exit", returns,
              "unsafe waits after load", waits, "final activity", rows[-1][2])


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
