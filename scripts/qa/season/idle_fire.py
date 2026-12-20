"""Summarize off-duty exposure without recording resident names or identifiers."""
import re
import sys
from collections import Counter, defaultdict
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
    trace = folder / "residents.tsv"
    if trace.exists():
        return report(trace.read_text().splitlines(), [tick for _, tick in steps])
    # Pre-cohort replays sampled only the exposed pair on rendered frames.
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


DANGER = {"Heat", "Smoke", "TaintedSmoke", "Flames"}


def report(lines, ticks):
    require(len(ticks) >= 270, "Short settlement watch")
    cohort = defaultdict(list)
    expected = [0, *ticks]
    for line in lines:
        tick, index, site, behavior, action = line.split("\t")
        rows = cohort[int(index)]
        require(len(rows) < len(expected) and int(tick) == expected[len(rows)], "Unexpected resident clock")
        require(site in DANGER | {"Clear", "Inside", "Gone"} and behavior and action, "Invalid resident state")
        rows.append((site, behavior, action))
    require(cohort and sorted(cohort) == list(range(len(cohort))) and
            all(len(rows) == len(expected) for rows in cohort.values()), "Incomplete settlement trace")
    exposed = {i for i, rows in cohort.items() if rows[0][0] in DANGER and rows[0][1] == "WanderRootBehavior"}
    require(exposed, "Missing exposed wanderers")
    print("residents", len(cohort), "steps", len(ticks), "final activities", Counter(r[-1][1] for r in cohort.values()))
    for i, rows in cohort.items():
        danger = [(age, site, behavior, action) for age, (site, behavior, action) in enumerate(rows)
                  if age and site in DANGER]
        if i not in exposed and not danger and rows[-1][0] != "Gone":
            continue
        clear = next((n for n, row in enumerate(rows) if row[0] in {"Clear", "Inside"}), None)
        later = [age for age, *_ in danger if clear is not None and age > clear]
        print(i, "first safe", clear, "later exposures", len(later), "final", rows[-1],
              "exposure after load", Counter(row[1:] for row in danger))


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
