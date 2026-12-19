"""Audit four original plants and food moving through both Iron Teeth farms."""
import re
import sys
from collections import defaultdict
from pathlib import Path

from check import check_archive, digest, observed_steps, require
from crop import sample
from deck import at, world
from food import audit_food


DAWN = "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6"
SITES = {x + 128*(y + 128*16): (x, y) for y in (71, 72) for x in (64, 65)}
EVENT = re.compile(r"PLOT cell=(\d+) day=(\d+) time=(\S+) revision=(\d+) pending=(True|False) stage=(growing|ripe|gone) ash=([01])")


def changes(log, marked, replanted=()):
    # Stage tracks the original plant throughout the run. Only a saved
    # replacement at the same coordinates can justify a later receipt.
    events = defaultdict(list)
    for line in log.splitlines():
        if not line.startswith("PLOT "):
            continue
        match = EVENT.fullmatch(line)
        require(match, "Malformed plot reading")
        cell, day, fraction, revision, pending, stage, ash = match.groups()
        when = (int(day) - 219) * 768 + round(float(fraction) * 768)
        require(0 <= float(fraction) < 1 and 0 <= when < 1536, "Outside two farm days")
        require(int(revision) == (2 + 3 * when) // 5, "Plot clock mismatch")
        events[int(cell)].append((when, pending == "True", stage, int(ash)))
    require(events.keys() == SITES.keys(), "Wrong field")
    for cell, rows in events.items():
        require(rows[0] == (0, marked, "growing", 0), "Unexpected opening order")
        for (then, order, prior, before), (now, pending, stage, ash) in zip(rows, rows[1:]):
            require(now >= then and (not pending or order), "Reordered or repeated fertilization")
            require((order and not pending) == (ash > before), "Order must match a soil receipt")
            if ash > before:
                new_crop = prior == stage == "gone" and cell in replanted and now > then
                require(prior == stage == "growing" or new_crop, "Late dose")
            require(ash >= before, "Worked fertilizer disappeared during the two-day harvest trial")
            if prior != stage:
                require((prior, stage) in (("growing", "ripe"), ("ripe", "gone")), "Wrong plant sequence")
            else:
                require(ash != before, "Repeated observation")
    return events


def demand_history(events):
    # Ripe plants no longer accept fertilizer. An untreated plot becomes
    # eligible again after harvest, even if no new ash has arrived.
    demand = [len(SITES)]
    changes_by_time = defaultdict(int)
    for rows in events.values():
        eligible = True
        for when, pending, stage, _ in rows:
            due = pending and stage != "ripe"
            changes_by_time[when] += int(due) - int(eligible)
            eligible = due
    for _, delta in sorted(changes_by_time.items()):
        if delta:
            demand.append(demand[-1] + delta)
    return demand


def check_panel(log, marked, events):
    reports = [line for line in log.splitlines() if line.startswith("PLOT_PANEL ")]
    if not marked:
        require(not reports, "Unmarked field showed fertilizer orders")
        return
    require(reports and reports[0].endswith(
        ("Marked plots 4 · Need ash 4 · On the way 0 / Fertile ash available in district storage 1",
         "Plots 4 · Need ash 4 · Incoming 0 / District fertile ash 1")),
        "Wrong initial marks, demand or supply")
    remaining = []
    for line in reports:
        match = re.search(r"(?:Marked plots|Plots) (\d+) · Need ash (\d+) · (?:On the way|Incoming) (\d+) / ", line)
        require(match, "Missing workplace counts")
        plots, due, trips = map(int, match.groups())
        require(plots == 4 and due + trips <= plots, "Lost plot or double-counted a delivery")
        if not remaining or remaining[-1] != due + trips:
            remaining.append(due + trips)
    require(0 in remaining and remaining == demand_history(events), "Demand disagrees with plot history")
    require(any(re.search(r"(?:On the way|Incoming) 1 / No free fertile ash", line) for line in reports),
            "No visible delivery with exhausted stock")


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == DAWN == digest(folder / "copy" / (folder.name + ".timber")), "Different dawn")
    mode = (folder / "crop").read_text()
    require(mode in ("plots", "plots-control"), "Unexpected plot trial")
    marked = mode == "plots"
    log = (folder / "game.log").read_text()
    log, finish, _ = log.partition("SEASON finished day=221")
    require(finish and not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Colony error or incomplete day")
    original, entities = world(source)
    ids = {cell: at(entities, "Kohlrabi", x, y, 16)["Id"] for cell, (x, y) in SITES.items()}
    _, final = world(folder / "end.timber")
    new_crops = [plant["Components"]["BlockObject"]["Coordinates"] for key, plant in final.items()
                 if key not in entities and plant["Template"] == "Kohlrabi" and "Growable" in plant["Components"]]
    replanted = {cell for cell, (x, y) in SITES.items() if {"X": x, "Y": y, "Z": 16} in new_crops}
    events = changes(log, marked, replanted)
    check_panel(log, marked, events)
    growth = {}
    for tag, day in (("opening", 219), ("selected", 219), ("day-220", 220), ("end", 221)):
        file = folder / (tag + ".timber")
        state, _, reading, _, requests, _ = sample(file)
        _, plants = world(file)
        elapsed = (day - 219) * 768
        require(reading.time == day * 768 and (reading.tick - 1904) * 5 + reading.phase // 2000000 ==
                2 + 3 * elapsed, "Incorrect farm clock")
        if day == 219:
            require(state == original, "Changed opening field")
        marks = set(map(int, requests.split(","))) if requests else set()
        require(marks == (set(SITES) if marked and tag != "opening" else set()), "Field marks changed")
        for cell, key in ids.items():
            rows = [row for row in events[cell] if row[0] <= elapsed]
            _, _, stage, expected_ash = rows[-1]
            plant = plants.get(key)
            require((stage == "gone") == (plant is None), "Original plant identity mismatch")
            if plant:
                active = plant["Components"].get("Growable")
                require((stage == "growing") == bool(active), "Unexpected maturity")
                if tag == "day-220" and active:
                    growth[cell] = active["GrowthProgress"]
            strength = (reading.air[cell] >> 9) & 63
            require(strength == expected_ash, "Observed soil and saved dose disagree")
    ticks = [tick for _, tick in observed_steps(folder, log)]
    require(ticks == list(range(1905, reading.tick + 1)), "Dispatch gap")
    for cell, rows in events.items():
        print("Plot", SITES[cell], "day 220 progress", growth.get(cell), rows)
    return events, growth, audit_food(folder, finish=221)


def compare(treated, control):
    trials = []
    for folder, mode in ((treated, "plots"), (control, "plots-control")):
        require((folder / "crop").read_text() == mode, "Incorrect plot pair")
        trials.append(audit(folder, folder / "copy" / (folder.name + ".timber")))
    # Each private observer embeds its own ForestDrill ID. Its assembly
    # cannot have an identical digest. Require byte equality of gameplay code.
    for asset in ("ComputeShaders/wildfire_compute_mac", "Scripts/Wildfire.Core.dll",
                  "Scripts/Wildfire.Timberborn.dll"):
        files = [folder / "probe" / asset for folder in (treated, control)]
        require(digest(files[0]) == digest(files[1]), "Different builds")
    (plots, growth, food), (base, untreated, meals) = trials
    for cell, point in SITES.items():
        def first(events, stage):
            return next((tick for tick, _, name, _ in events[cell] if name == stage), None)
        print(point, "applied", next((t for t, pending, _, _ in plots[cell] if not pending), None),
              "dawn growth lift (pp)", round(100 * (growth[cell] - untreated[cell]), 3),
              "ripe and gone (treated/control)", [(first(plots, s), first(base, s)) for s in ("ripe", "gone")])
    print("Farm output (treated/control)", food[-1].produced, meals[-1].produced)


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
