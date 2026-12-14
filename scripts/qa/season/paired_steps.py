"""Compare the same farm ticks without conflating rebuilds, captures and collections."""
import statistics
import sys
from collections import defaultdict
from pathlib import Path

from check import require, tick_samples
from farm_cost import compare
from frames import intervals


def isolated(rows, plans):
    require(sum(row.steps for row in rows) == len(plans), "Incomplete paired trial")
    result = {}
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.collections or row.capture:
            continue
        plan = plans[index - 1]
        result[int(plan["tick"])] = (plan["layout_change"], row)
    return result


def control(folder):
    log = (folder / "game.log").read_text().partition("SEASON finished day=220")[0]
    rows = intervals((folder / "frames.tsv").read_text(), log, 1904, 2365)
    return isolated(rows, tick_samples(log, "wildfire_owned_runtime_profile", 1904, 2365))


def pairs(before, after):
    result = defaultdict(list)
    for tick in sorted(before.keys() & after.keys()):
        reason, a = before[tick]
        other, b = after[tick]
        if reason == other:
            result[reason != "None"].append((a, b))
    return result


def report(groups):
    for rebuild, matches in sorted(groups.items()):
        print(f"Rebuilt={rebuild}  matched ticks={len(matches)}")
        for field in ("dispatch_ms", "ms"):
            differences = [getattr(b, field) - getattr(a, field) for a, b in matches]
            print(f"{field}  faster={sum(d < 0 for d in differences)}  "
                  f"median paired change={statistics.median(differences):+.2f} ms")


if __name__ == "__main__":
    baseline, candidate = map(Path, sys.argv[1:])
    compare([baseline, candidate])
    report(pairs(control(baseline), control(candidate)))
