"""Summarize off-duty exposure without recording resident names or identifiers."""
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

from check import check_archive, observed_steps, require
from district import world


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
        cohort = report(trace.read_text().splitlines(), [tick for _, tick in steps])
        return recovery(cohort, residents_at(folder / "opening.timber"), residents_at(folder / "end.timber"))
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
    return cohort


def residents_at(path):
    return {e["Id"]: e["Components"] for e in world(path)["Entities"]
            if e["Template"] in ("BeaverAdult", "BeaverChild") and e["Components"]["Character"]["Alive"]}


def recovery(cohort, opening, end):
    # The observer indexes the opening roster by GUID. Births can change
    # that order, so match the end checkpoint by identity, never by index.
    require(len(opening) == len(cohort), "Opening population mismatch")
    outcomes = Counter()
    for i, key in enumerate(sorted(opening)):
        before = opening[key]
        after = end.get(key)
        if after is None:
            outcomes["missing"] += 1
            continue
        outcomes["survived"] += 1
        if injury(after) < injury(before):
            outcomes["worse injury"] += 1
        if cohort[i][0][0] in DANGER and cohort[i][0][1] == "WanderRootBehavior":
            job = before.get("Worker", {}).get("Workplace")
            if job and job == after.get("Worker", {}).get("Workplace"):
                outcomes["exposed wanderers retaining jobs"] += 1
            print(i, "activities after load", sorted({row[1] for row in cohort[i][1:]}))
    print("opening roster at last checkpoint", outcomes)
    return outcomes


def injury(resident):
    return next((n["Points"] for n in resident["NeedManager"]["Needs"] if n["Name"] == "Injury"), 0)


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
