"""Follow a single industrial spark through the next dawn in a working district."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection, summarize
from factory import read_world
from midgame import SOURCE

ORIGIN = 34 + 128 * (24 + 128 * 9)


def audit(folder, source):
    check_archive(folder)
    mode = (folder / "factory-day").read_text()
    require(mode in ("day", "day-held") and digest(source) == digest(folder/"copy"/(folder.name+".timber")),
            "Unexpected settlement")
    if mode == "day":
        require(digest(source) == SOURCE, "Unrecognized day 452 source")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=453" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    start, end = [Reading(folder/name, 128) for name in ("opening.timber", "end.timber")]
    require(start.time == 452*768+351 and start.tick == 0 and not projection(start)
            and end.time == 453*768 and start.seed == end.seed != 0, "Wrong colony clock or active opening")
    initial = read_world(start.path)
    wind = initial["Singletons"]["WindService"]
    require(wind["NextWindChangeTime"] == (452.75 if mode == "day-held" else 452.5132), "Unexpected forecast")
    observed = observed_steps(folder, log)
    check_elapsed(start, end, observed)
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [tick for _, tick in observed] and fields[end.tick] == projection(end),
            "Fire observations do not cover all dispatches through dawn")
    require(fields[1].get(ORIGIN, (0,))[0] >> 13, "Ignition missing at factory")
    factories = {e["Id"] for e in initial["Entities"] if e["Template"] == "ExplosivesFactory.Folktails"}
    survivors = {e["Id"] for e in read_world(end.path)["Entities"]} & factories
    require(len(factories) == 3 and len(survivors) < len(factories), "No loss of a native factory")
    print("Factories lost", len(factories - survivors))
    history = {tick: summarize(rows) for tick, rows in fields.items()}
    for key in ("fire", "flash", "heat", "smoke", "ash"):
        peak = max(history, key=lambda t: history[t][key])
        last = max((t for t, row in history.items() if row[key]), default=0)
        print(key, "peak", history[peak][key], "at", peak, "last", last, "at dawn", history[end.tick][key])
    require(history[end.tick]["ash"] and max(row["fire"] for row in history.values()) > 1,
            "Expected spread and residual ash")
    require(all(not any(row[key] for key in ("fire", "flash", "smoke", "heat"))
                for tick, row in history.items() if tick > end.tick - 60), "District never cooled for 60 steps")
    print("Dispatches", end.tick, "residents", start.beavers, end.beavers,
          "district images", len(list(folder.glob("district-*.png"))))
    return fields


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
