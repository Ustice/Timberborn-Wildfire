"""Check planting priority with a mix of bare seedbeds and growing crops."""
import json
import re
import sys
import zipfile
from pathlib import Path

from ash import field
from ash_loss import stock
from check import Reading, check_archive, digest, observed_steps, require
from crop import SATCHEL, UNIT
from deck import at, world

CONTROL = 270788
MARKED = {270789, 270917, 271429}
BEDS = MARKED | {CONTROL}
JOB = "Wildfire.FertilizerJob"


def changes(log, target):
    # A final green field alone cannot tell paired planting from a late visit.
    states = {cell: [] for cell in BEDS}
    for tick, cell, planted, dose in re.findall(r"^SOW t=(\d+) cell=(\d+) planted=(True|False) dose=(\d+)", log, re.M):
        states[int(cell)].append((int(tick), planted == "True", int(dose)))
    paired, visited = set(), set()
    for cell, rows in states.items():
        require(rows and rows[0] == (0, False, 0), f"Unexpected opening at {cell}")
        require(all(a[0] < b[0] for a, b in zip(rows, rows[1:])), "Unordered observations")
        path = [(planted, dose) for _, planted, dose in rows[1:]]
        if cell == CONTROL:
            require(path == [(True, 0)], "Ordinary planting displaced or fertilized")
        elif path == [(False, 1), (True, 1)]:
            paired.add(cell)
        elif path == [(True, 0), (True, 1)]:
            visited.add(cell)
        else:
            raise ValueError(f"Unexpected planting or dose at {cell}: {path}")
    require(target in paired and visited, "Missing paired delivery or follow-up visit")
    return states


def carrier(entities):
    workers = [(key, row["Components"]) for key, row in entities.items()
               if row["Components"].get(JOB, {}).get("Phase") == 2]
    require(len(workers) == 1, "Expected the first delivery in flight")
    key, worker = workers[0]
    manager = worker["BehaviorManager"]
    require(manager["RunningExecutorId"] == "FertilizerExecutor" and manager["ReturnToBehavior"] and
            worker[JOB]["OrderCell"] in MARKED and worker[SATCHEL]["Storage"]["Goods"] == [UNIT],
            "Missing planting job, target or dose")
    return key, worker[JOB]


def checkpoint(path, marks, finished=False):
    with zipfile.ZipFile(path) as archive:
        orders = json.loads(archive.read("world.json"))["Singletons"]["WildfireFertilizeDesignations"]
    require(set(map(int, orders["Maintained"].split(","))) == marks, f"Field marks changed at {path.name}")
    entities = world(path)[1]
    reading = Reading(path, 128)
    require(field(reading) + sum(n for *_, n in stock(entities)) == 41, f"Ash balance changed at {path.name}")
    for cell in BEDS:
        require((reading.air[cell] >> 9 & 63) == int(finished and cell in MARKED), f"Wrong dose at {cell}")
        if finished:
            at(entities, "Kohlrabi", cell % 128, cell // 128 % 128, 16)
    return reading.tick, entities


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    require("SEASON end" in log and not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Incomplete trial or native error")
    mode = (folder / "crop").read_text()
    require(mode in ("sowing", "sowing-resume"), "Unexpected sowing trial")
    resume = mode == "sowing-resume"
    original = {271296, 271297, 271424, 271425}
    marks = original | MARKED
    start, opening = checkpoint(folder / "opening.timber", marks if resume else original)
    paused, marked = checkpoint(folder / "marked.timber", marks)
    require(start == paused == Reading(source, 128).tick, "Farm moved while paused")
    if resume:
        saved = carrier(world(source)[1])
        require(carrier(opening) == carrier(marked) == saved, "Reload changed the farmer or the destination")
    else:
        carried, workers = checkpoint(folder / "sowing.timber", marks)
        require(carried > start, "Expected a new delivery")
        saved = carrier(workers)
    end, _ = checkpoint(folder / "end.timber", marks, finished=True)
    ticks = [tick for _, tick in observed_steps(folder, log)]
    require(end >= start + 60 and ticks == list(range(start + 1, end + 1)), "Dispatch gap or short trial")
    for cell, rows in sorted(changes(log, saved[1]["OrderCell"]).items()):
        print(mode, cell, [(start + step, planted, dose) for step, planted, dose in rows[1:]])
    print("Four plots planted, three treated, 41 ash conserved.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
