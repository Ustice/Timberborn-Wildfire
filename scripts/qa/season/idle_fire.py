"""Summarize off-duty exposure without recording resident names or identifiers."""
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path
from typing import NamedTuple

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
        print(index, "samples", len(rows), "first route clear", first, "unsafe after exit", returns,
              "unsafe waits after load", waits, "final activity", rows[-1][2])


DANGER = {"Heat", "Smoke", "TaintedSmoke", "Flames"}


class Reading(NamedTuple):
    site: str
    behavior: str
    action: str
    air: str | None = None  # Older traces recorded only walking hazards.

    @property
    def exposed(self):
        return self.site in DANGER or self.air == "Exposed"

    @property
    def exposed_wanderer(self):
        return self.behavior == "WanderRootBehavior" and self.exposed


def report(lines, ticks):
    require(len(ticks) >= 270, "Short settlement watch")
    cohort = defaultdict(list)
    expected = [0, *ticks]
    columns = None
    for line in lines:
        fields = line.split("\t")
        columns = columns or len(fields)
        require(len(fields) == columns and columns in (5, 6), "Inconsistent resident columns")
        tick, index, *state = fields
        row = Reading(*state)
        rows = cohort[int(index)]
        require(len(rows) < len(expected) and int(tick) == expected[len(rows)], "Unexpected resident clock")
        require(row.site in DANGER | {"Clear", "Inside", "Gone"} and row.behavior and row.action,
                "Invalid resident state")
        if row.air is not None:
            allowed = {"-"} if row.site in {"Inside", "Gone"} else {"Clear", "Exposed"}
            require(row.air in allowed, "Invalid air reading")
        rows.append(row)
    require(cohort and sorted(cohort) == list(range(len(cohort))) and
            all(len(rows) == len(expected) for rows in cohort.values()), "Incomplete settlement trace")
    require(any(rows[0].exposed_wanderer for rows in cohort.values()), "Missing exposed wanderers")
    print("residents", len(cohort), "steps", len(ticks),
          "final activities", Counter(rows[-1].behavior for rows in cohort.values()))
    for i, rows in cohort.items():
        summarize(i, rows)
    return cohort


def summarize(i, rows):
    danger = [age for age, row in enumerate(rows) if age and row.site in DANGER]
    exposed = [row for row in rows[1:] if row.air == "Exposed"]
    if not (rows[0].exposed or danger or exposed or rows[-1].site == "Gone"):
        return
    clear = next((n for n, row in enumerate(rows) if row.site in {"Clear", "Inside"}), None)
    later = sum(age > clear for age in danger) if clear is not None else 0
    print(i, "first route clear or inside", clear, "later route hazards", later, "final", rows[-1],
          "route hazards after load", Counter(rows[age][:3] for age in danger))
    if rows[0].air is not None:
        safe = next((n for n, row in enumerate(rows) if row.site == row.air == "Clear"), None)
        waits = sum(row.site == "Clear" and row.behavior == "WanderRootBehavior" and row.action == "WaitExecutor"
                    for row in exposed)
        print(i, "first outdoor safe wait position", safe, "after load air exposure samples", len(exposed),
              "walkable exposed idle wait samples", waits)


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
        if cohort[i][0].exposed_wanderer:
            job = before.get("Worker", {}).get("Workplace")
            if job and job == after.get("Worker", {}).get("Workplace"):
                outcomes["exposed wanderers retaining jobs"] += 1
            print(i, "activities after load", sorted({row.behavior for row in cohort[i][1:]}))
    print("opening roster at last checkpoint", outcomes)
    return outcomes


def injury(resident):
    return next((n["Points"] for n in resident["NeedManager"]["Needs"] if n["Name"] == "Injury"), 0)


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
