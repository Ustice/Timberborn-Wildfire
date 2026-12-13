"""Compare paced midgame dispatches at identical native clock boundaries."""
import json
import math
import statistics
import sys
from pathlib import Path
from typing import NamedTuple

from check import digest, require
from midgame import audit, compare


class Check(NamedTuple):
    elapsed: float
    closure: float
    plan: float
    reused: bool
    collected: bool


def series(folder):
    log = (folder / "game.log").read_text().partition("SEASON finished day=454")[0]

    def records(prefix):
        rows = [dict(item.split("=", 1) for item in line.split()[1:])
                for line in log.splitlines() if line.startswith(prefix + " ")]
        require([int(row["tick"]) for row in rows] == list(range(1, 238)), "Unpaired timing series")
        return rows

    values = []
    for step, plan in zip(records("wildfire_timberborn_dispatch_completed"), records("wildfire_owned_runtime_profile")):
        require(plan["layout_compared"] == plan["native_projection_compared"] == "False",
                "Use separate timing and verification runs")
        total, closure, planning = float(step["elapsed_ms"]), float(plan["closure_ms"]), float(plan["plan_ms"])
        require(all(math.isfinite(v) and v >= 0 for v in (total, closure, planning)) and total >= closure + planning,
                "Invalid component timing")
        collections = int(plan["gc_collections"])
        require(collections >= 0 and plan["layout_reused"] in ("True", "False"), "Invalid lifecycle diagnostics")
        values.append(Check(total, closure, planning, plan["layout_reused"] == "True", collections > 0))
    return values


def describe_collections(label, values):
    # The collection counter covers lifecycle preparation, a subset of the dispatch.
    for reused in (False, True):
        for collected in (False, True):
            group = [row.elapsed for row in values if row.reused == reused and row.collected == collected]
            if group:
                print(f"{label} reused={reused} collection={collected} checks={len(group)} "
                      f"median_ms={statistics.median(group):.2f} over_500_ms={sum(ms > 500 for ms in group)}")


def summary(values):
    elapsed = [row.elapsed for row in values]
    rebuilt = [row for row in values if not row.reused]
    require(0 < len(rebuilt) < len(values), "Need both full and reused plans")
    return {
        "steps": len(values), "seconds": round(sum(elapsed) / 1000, 2),
        "median": round(statistics.median(elapsed), 2),
        "p95": round(statistics.quantiles(elapsed, n=20)[18], 2),
        "slow": sum(ms > 500 for ms in elapsed),
        "closure": round(statistics.median(row.closure for row in values), 2),
        "full": len(rebuilt), "plan": round(statistics.median(row.plan for row in rebuilt), 2),
        "distribution": [sum(lo <= ms < lo + 100 for ms in elapsed) for lo in range(0, 800, 100)] +
                        [sum(ms >= 800 for ms in elapsed)]
    }


def report(before, after):
    shader = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(before / shader) == digest(after / shader), "Shader changed")
    a, b = audit(before), audit(after)
    require(a[2] == b[2] == 3, "Use the two midgame-paced runs")
    compare(a, b)
    times = [series(before), series(after)]
    for label, run in zip(("Before", "After"), times):
        describe_collections(label, run)
    return [[summary(run[start:stop]) for run in times] for start, stop in [(0, 237), (0, 83), (83, 237)]]


if __name__ == "__main__":
    print(json.dumps(report(*map(Path, sys.argv[1:]))))
