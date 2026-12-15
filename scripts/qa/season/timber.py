"""Compare native cutting yield on the same trees before and after an incident."""
import base64
import csv
import re
import sys
from pathlib import Path
from collections import Counter
from dataclasses import dataclass

from check import Reading, check_archive, digest, require
from deck import world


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


def timber_snapshot(file):
    runtime, entities = world(file)
    trees = {key: row["Components"] for key, row in entities.items() if row["Template"] in ("Pine", "Birch", "Oak")}
    timber = read(file.with_name("timber-" + file.stem + ".csv"), trees)
    partial = {}
    for key, item in timber.items():
        saved = trees[key].get("Wildfire.PlantRemainderV1:Cuttable")
        if 0 < item.logs < item.declared:
            require(saved == {"Good": "Log", "Capacity": item.declared, "Amount": item.logs},
                    "Live and serialized timber disagree")
            partial[key] = item.logs
        elif item.enabled:
            require(saved is None, "Unexpected supplement on full or cut tree")
    damage = {}
    for line in runtime["Snapshot"].splitlines():
        if line.startswith("BURN\t"):
            _, name, amount, tick = line.split("\t")
            owner = base64.b64decode(name, validate=True).decode()
            if owner.startswith("tree_cuttable:entity:"):
                damage[owner.split(":")[-1]] = (int(amount), int(tick))
    return runtime, timber, partial, damage


def audit_timber(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=" + (folder/"season").read_text() in log and
            not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Unfinished or failed timber watch")
    first = folder/"opening.timber"
    opening, trees, before, damage = timber_snapshot(first)
    if (folder/"timber").read_text() != "burn":
        saved, original, partial, _ = timber_snapshot(source)
        require(partial and saved == opening and original == trees and partial == before,
                "Expected identical fire state, active partials and native log counts at reload")
    receipts = [(int(tick), key, int(count)) for tick, key, count in
                re.findall(r"^wildfire_standing_timber tick=(\d+) entity=([a-f0-9-]+) lost=(\d+)$", log, re.M)]
    require(len(set((tick, key) for tick, key, _ in receipts)) == len(receipts), "Repeated receipt")
    start = last = Reading(first).tick
    for file in [*sorted(folder.glob("wood-*.timber")), folder/"end.timber"]:
        tick = Reading(file).tick
        _, current, now, damaged = timber_snapshot(file)
        losses = Counter()
        for when, key, amount in receipts:
            if last < when <= tick:
                require(amount > 0 and key in trees and key in damaged and
                        damaged[key][0] > damage[key][0] and damaged[key][1] >= when, "Loss without new damage")
                losses[key] += amount
        for key in now:
            require(key in trees and trees[key].logs - losses[key] == now[key], "Standing wood balance changed")
        for key in losses:
            if key in current and current[key].logs:
                require(key in now, "Receipt left a full standing tree")
        print(file.stem, "tick", tick, "logs burned", sum(losses.values()), "partial trees", len(now),
              "remaining on those trees", sum(now.values()))
        last, trees, damage = tick, current, damaged
    require(all(start < when <= last for when, _, _ in receipts), "Receipt outside watch")
    if (folder/"timber").read_text() == "burn":
        require(receipts, "No mature timber affected in this run")


if __name__ == "__main__":
    audit_timber(*map(Path, sys.argv[1:]))
