"""Compare native cutting yield on the same trees before and after an incident."""
import csv
from collections import Counter
from dataclasses import dataclass

from check import require


@dataclass(frozen=True)
class Wood:
    enabled: bool
    removed: bool
    logs: int
    declared: int


def read(file, trees):
    result = {}
    with file.open(newline="") as stream:
        for key, enabled, removed, logs, declared in csv.reader(stream):
            require(key in trees and key not in result, "Unexpected or duplicate timber owner")
            require({enabled, removed} <= {"True", "False"}, "Malformed cutting yield state")
            item = Wood(enabled == "True", removed == "True", int(logs), int(declared))
            require(item.declared > 0 and 0 <= item.logs <= item.declared, "Invalid log count")
            require((item.enabled and not item.removed) == (item.logs > 0), "Inconsistent cutting yield")
            result[key] = item
    require(result.keys() == trees.keys(), "Incomplete timber census")
    return result


def compare_timber(folder, before, after, damage, deaths):
    opening, final = folder/"timber-opening.csv", folder/"timber-end.csv"
    if not opening.exists() and not final.exists():
        return  # Historical district runs predate the census.
    start, end = read(opening, before), read(final, after)
    retained = start.keys() & end.keys()
    require(all(start[k].declared == end[k].declared for k in retained), "Tree definition changed")
    for label, group in (("fire deaths", set(deaths)), ("other damaged", damage - set(deaths))):
        ids = group & retained
        print("timber", label, "trees", len(ids), "missing", len(group - retained),
              "with logs", sum(start[k].logs > 0 for k in ids), sum(end[k].logs > 0 for k in ids),
              "standing logs", sum(start[k].logs for k in ids), sum(end[k].logs for k in ids),
              "changes", Counter((before[k]["Template"], start[k].logs, end[k].logs) for k in ids))


def log_stocks(entities):
    stocks = Counter()
    for entity in entities:
        for name, inventory in entity["Components"].items():
            if name.startswith("Inventory:"):
                for row in inventory.get("Storage", {}).get("Goods", []):
                    if row["Good"] == "Log":
                        stocks[entity["Template"], name] += row["Amount"]
    return stocks


def salvage(before, after, current, following, killed):
    # Net inventory movement cannot establish which worker delivered a specific log.
    previous = sum(current[k].logs for k in killed)
    remaining = sum(following[k].logs for k in killed & following.keys())
    changed = {k for k in current.keys() & following.keys() if current[k].logs != following[k].logs}
    start, end = log_stocks(before), log_stocks(after)
    print("previous fire deaths", "standing logs", previous, remaining, "changed trees", len(changed & killed),
          "other changes", len(changed - killed), "new trees", len(following.keys() - current.keys()),
          "missing", len(current.keys() - following.keys()))
    print("all standing", sum(v.logs for v in current.values()), sum(v.logs for v in following.values()),
          "inventory gains", end - start, "losses", start - end)
