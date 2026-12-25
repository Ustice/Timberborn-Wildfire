"""Check planting priority with a mix of bare seedbeds and growing crops."""
import re
import sys
from pathlib import Path

from ash_balance import stock, total_ash
from check import Reading, check_archive, check_player, digest, observed_steps, require
from crop import SATCHEL, UNIT
from deck import at
from rebuild import read_save, world

CONTROL = 270788
MARKED = {270789, 270917, 271429}
BEDS = MARKED | {CONTROL}
JOB = "Wildfire.FertilizerJob"
CANCELLED = -1
REPAINTED = 271429
SPARE_BED = 270789
WORKED_SOIL = 7


def check_receipts(log):
    # Worker zero carried the cancelled job's unit through both saves.
    # The other worker numbers are local to this trial.
    held = {0: SPARE_BED}
    paid = set()
    for line in log.splitlines():
        sample = re.fullmatch(r"SOW t=\d+ cell=(\d+) planted=\w+ dose=1", line)
        if sample:
            require(int(sample[1]) in paid, "Soil dose preceded the inventory debit")
        if not line.startswith("DOSE "):
            continue
        event = re.fullmatch(r"DOSE worker=(\d+) held=([01]) cell=(\d+) seedbed=(True|False) planted=(True|False)", line)
        require(event, "Invalid planting receipt")
        worker, amount, cell = map(int, event.groups()[:3])
        require(cell in MARKED and cell not in paid, "Duplicate or unrelated treatment")
        seedbed, planted = event[4] == "True", event[5] == "True"
        require(seedbed != planted and seedbed == (cell == REPAINTED), "Delivery does not match plant state")
        if seedbed:
            require(worker != 0, "Cancelled worker reclaimed the replacement mark")
        if amount:
            require(worker not in held and cell not in held.values(), "Overlapping pickups")
            held[worker] = cell
        else:
            require(held.pop(worker, None) == cell, "Missing pickup or changed worker or plot")
            paid.add(cell)
    require(not held and paid == MARKED, "Expected the saved dose and two new pickups")


def changes(log, target, repaint=False):
    # A final green field alone cannot tell paired planting from a late visit.
    cancelled = target == CANCELLED
    if cancelled:
        check_receipts(log)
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
        elif cancelled and cell == SPARE_BED:
            require(path == [(True, 1)], "Expected planting and the saved dose in one sample")
        elif path == [(False, 1), (True, 1)]:
            paired.add(cell)
        elif path == [(True, 0), (True, 1)]:
            visited.add(cell)
        else:
            raise ValueError(f"Unexpected planting or dose at {cell}: {path}")
    require(paired and visited, "Missing paired delivery or follow-up visit")
    if cancelled:
        require(paired == {REPAINTED}, "Replacement seedbed was not treated before planting")
    elif not repaint:
        require(target in paired, "The saved delivery missed its seedbed")
    return states


def carrier(entities, *, cancelled=False):
    workers = [(key, row["Components"]) for key, row in entities.items()
               if row["Components"].get(JOB, {}).get("Phase") == 2]
    require(len(workers) == 1, "Expected the first delivery in flight")
    key, worker = workers[0]
    manager = worker["BehaviorManager"]
    require(manager.get("RunningBehavior") == key + ":FertilizerBehavior" and
            manager.get("RunningExecutorId") == "FertilizerExecutor" and manager.get("ReturnToBehavior") is True and
            worker[SATCHEL]["Storage"]["Goods"] == [UNIT],
            "Missing planting job, target or dose")
    cell = worker[JOB]["OrderCell"]
    require(cell == CANCELLED if cancelled else cell in MARKED, f"Unexpected saved destination {cell}")
    return key, worker[JOB]


def check_plans(state, marks):
    orders = state["WildfireFertilizeDesignations"]
    require(sorted(map(int, orders["Maintained"].split(","))) == sorted(marks) and
            not orders["CropDesignations"] and not orders["ForestryDesignations"], "Field marks changed")
    # Maintaining a dose and designating a planting area are independent orders.
    plots = {(p["X"], p["Y"], p["Z"]) for p in state["PlantingService"]["PlantingMap"].get("Kohlrabi", [])}
    require(all((cell % 128, cell // 128 % 128, 16) in plots for cell in BEDS), "Missing native seedbed")


def dose_windows(start, history):
    # SowingWatch reads all four plots together and prints only changes.
    # Any observed frame before a plot's first dose saw it empty.
    samples = {tick for rows in history.values() for tick, _, _ in rows}
    windows = {}
    for cell in MARKED:
        first = next(tick for tick, _, dose in history[cell] if dose)
        previous = max(tick for tick in samples if tick < first)
        windows[cell] = start + previous, start + first
    return windows


def check_soil(snapshot, tick, windows):
    # Loose ash gives the same growth bonus but is available to a gatherer.
    pending = windows.copy()
    for line in snapshot.splitlines():
        if not line.startswith("ASH\t"):
            continue
        cell, quality, units, source, created, updated, _, first_day, last_day = map(int, line.split("\t")[1:])
        if cell not in BEDS:
            continue
        require(cell in pending, f"Unexpected or duplicate dose at {cell}")
        before, observed = pending.pop(cell)
        require((quality, units, source) == (1, 1, WORKED_SOIL), f"Expected one clean worked dose at {cell}")
        require(before < created <= observed, f"Application time disagrees with observations at {cell}")
        require(updated == tick and first_day == last_day == 221, f"Stale dose or wrong decay day at {cell}")
    require(not pending, "Missing worked dose in saved soil")


def checkpoint(path, marks, *, windows=None):
    state, entities = read_save(path)
    check_plans(state, marks)
    reading = Reading(path, 128)
    require(total_ash(reading, stock(entities)) == 41, f"Ash balance changed at {path.name}")
    finished = windows is not None
    check_soil(state["WildfireRuntime"]["Snapshot"], reading.tick, windows or {})
    for cell in BEDS:
        require((reading.air[cell] >> 9 & 63) == int(finished and cell in MARKED), f"Wrong dose at {cell}")
        if finished:
            at(entities, "Kohlrabi", cell % 128, cell // 128 % 128, 16)
    return reading.tick, entities


def check_repaint(folder, marks, start, saved, marked):
    key, job = saved
    cancelled = job["OrderCell"] == CANCELLED
    require(cancelled or job["OrderCell"] == REPAINTED, "Repainted the wrong plot")
    require(carrier(marked, cancelled=True) == (key, dict(job, OrderCell=CANCELLED)), "Repaint changed the carrier")
    tick, workers = checkpoint(folder / "cancelled.timber", marks)
    farmer = workers[key]["Components"]
    require(tick == start + 3, "Expected the first three steps after cancellation")
    require(JOB not in farmer and farmer[SATCHEL]["Storage"]["Goods"] == [UNIT],
            "Farmer kept the cancelled job or lost its dose")
    behavior = farmer["BehaviorManager"]["RunningBehavior"]
    if cancelled:
        require(behavior == key + ":PlantBehavior" and
                farmer["Planter"]["PlantingCoordinates"] == {"X": 69, "Y": 67, "Z": 16},
                "Farmer did not resume planting another bed with the spare dose")
    else:
        require(behavior == key + ":YieldRemoverBehavior", "Farmer did not resume harvesting with the spare dose")


def audit(folder, source):
    check_archive(folder)
    check_player(folder)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    require("SEASON end" in log and not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Incomplete trial or native error")
    mode = (folder / "crop").read_text()
    require(mode in ("sowing", "sowing-resume", "sowing-repaint", "sowing-cancelled"), "Unexpected sowing trial")
    resume = mode != "sowing"
    cancelled = mode == "sowing-cancelled"
    repaint = mode == "sowing-repaint"
    original = {271296, 271297, 271424, 271425}
    marks = original | MARKED
    start, opening = checkpoint(folder / "opening.timber", marks if resume else original)
    paused, marked = checkpoint(folder / "marked.timber", marks)
    require(start == paused == Reading(source, 128).tick, "Farm moved while paused")
    if resume:
        saved = carrier(world(source)[1], cancelled=cancelled)
        require(carrier(opening, cancelled=cancelled) == saved, "Reload changed the farmer or the destination")
        if repaint or cancelled:
            check_repaint(folder, marks, start, saved, marked)
        else:
            require(carrier(marked) == saved, "Paused save changed the delivery")
    else:
        carried, workers = checkpoint(folder / "sowing.timber", marks)
        require(carried > start, "Expected a new delivery")
        saved = carrier(workers)
    history = changes(log, saved[1]["OrderCell"], repaint)
    end, final = checkpoint(folder / "end.timber", marks, windows=dose_windows(start, history))
    require(all(start + rows[-1][0] <= end for rows in history.values()), "Planting observation after final save")
    if repaint or cancelled:
        require(all(owner != saved[0] for owner, *_ in stock(final)),
                "Original farmer still has the spare dose")
    ticks = [tick for _, tick in observed_steps(folder, log)]
    require(end >= start + 60 and ticks == list(range(start + 1, end + 1)), "Dispatch gap or short trial")
    for cell, rows in sorted(history.items()):
        print(mode, cell, [(start + step, planted, dose) for step, planted, dose in rows[1:]])
    print("Four plots planted, three treated, 41 ash conserved.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
