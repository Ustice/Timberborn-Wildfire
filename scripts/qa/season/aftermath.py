"""Reload the dawn after a district incident and follow the next working day."""
import re
import sys
from pathlib import Path

from check import Reading, check_archive, digest, require
from district import district, tree_outcomes, world
from incident import trip_timing
from timber import read as read_timber, salvage


def validate_parent(folder):
    require(trip_timing(folder) == 1, "Expected default fire clock")
    district(folder, "volunteers")


def audit(folder, parent):
    check_archive(folder)
    require((folder/"completed-lock/lock.json").is_file() and (folder/"season").read_text() == "82",
            "Incomplete recovery trial")
    source = parent/"end.timber"
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong recovery save")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    observed, marker, _ = log.partition("SEASON finished day=82")
    require(marker and "wildfire_owned_runtime_initialized origin=saved_world " in observed, "Missing restart")
    opening, end = folder/"opening.timber", folder/"end.timber"
    original, loaded, last = map(Reading, (source, opening, end))
    require(vars(original) == vars(loaded) and loaded.time == 81*768, "Changed fire field or colony on load")
    before, after, final = map(world, (source, opening, end))

    def intakes(save):
        return {entity["Id"]: (entity["Components"]["BlockObject"], entity["Components"]["Wildfire.NaturalWaterOwnership"])
                for entity in save["Entities"] if entity["Template"] == "Wildfire.NaturalWaterIntake"}

    require(intakes(before) == intakes(after), "Intake location, ownership or saved receipt changed at restart")
    print("restored intakes", len(intakes(after)))

    def dead(save):
        return {e["Id"] for e in save["Entities"] if e["Components"].get("LivingNaturalResource", {}).get("IsDead")}

    def damage(save):
        snapshot = save["Singletons"]["WildfireRuntime"]["Snapshot"]
        return {line for line in snapshot.splitlines() if line.startswith("BURN\t")}

    def trees(save):
        return {e["Id"]: e["Components"] for e in save["Entities"] if e["Template"] in ("Oak", "Birch", "Pine")}

    parent_log = (parent/"game.log").read_text().partition("SEASON finished day=81")[0]
    killed = set(re.findall(r"^wildfire_timberborn_tree_killed_by_fire stable_id=tree_cuttable:entity:([a-f0-9-]+) ",
                            parent_log, re.M))
    start, restored, tomorrow = map(trees, (before, after, final))
    if (folder/"aftermath").exists():
        current = read_timber(folder/"timber-opening.csv", restored)
        following = read_timber(folder/"timber-end.csv", tomorrow)
        if (parent/"timber-end.csv").exists():
            require(read_timber(parent/"timber-end.csv", start) == current, "Live log yield changed at restart")
        salvage(after["Entities"], final["Entities"], current, following, killed)
    require(killed <= dead(before) and start.keys() == restored.keys(), "Missing tree at restart")
    require(all(tree.get("Yielder:Cuttable") == restored[k].get("Yielder:Cuttable") for k, tree in start.items()),
            "Tree cutting yield changed at restart")
    require(not re.search(r"^wildfire_timberborn_tree_(?:killed_by_fire|burned_leftover_applied) ",
                          observed.partition("SEASON opening day=")[0], re.M), "Replayed a tree consequence on load")
    print("fire deaths", len(killed), "still dead next dawn", len(killed & dead(final)),
          "no longer present", len(killed - tomorrow.keys()))
    require(damage(before) == damage(after) and dead(before) == dead(after), "Damage or mortality changed at load")
    require(last.time == 82*768 and loaded.seed == last.seed and
            (last.tick-loaded.tick)*10000000 + last.phase-loaded.phase == 768*6000000, "Recovery clock drift")
    ticks = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched .*?tick=(\d+) ", observed, re.M)]
    require(ticks == list(range(loaded.tick+1, last.tick+1)), "Missing or repeated dispatch")
    print("reload", len(loaded.cells), "cells", len(damage(after)), "damage records", len(dead(after)), "dead resources")
    tree_outcomes(folder, after["Entities"], final, observed, loaded.tick)
    print(len(ticks), "fire steps", "beavers", loaded.beavers, last.beavers, "water", loaded.water, last.water,
          "burning", sum(bool(v >> 13) for v in loaded.cells), sum(bool(v >> 13) for v in last.cells))


if __name__ == "__main__":
    if len(sys.argv) == 2:
        validate_parent(Path(sys.argv[1]))
    else:
        audit(*map(Path, sys.argv[1:]))
