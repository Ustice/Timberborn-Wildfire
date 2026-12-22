"""Follow the final ash dose into Timberborn's own soil simulation."""
import base64
import json
from pathlib import Path
import re
import struct
import sys
from zipfile import ZipFile

from ash_balance import stock, total_ash
from ash_dawn import CLEAN, TAINTED, WORKED, singletons
from badtide_roots import soil_slot
from check import Reading, check_archive, check_package, digest, require
from deck import world

DAYS = {CLEAN: 207, WORKED: 207, TAINTED: 192}
AREA = 128 * 128


def prepare(source, output):
    """Leave one dose per test site on the eve of decay on a private day 221 copy."""
    opening = Reading(source, 128)
    require(opening.day == 221, "Expected the first dawn trial's settled save")
    with ZipFile(source) as original, ZipFile(output, "x") as copy:
        for item in original.infolist():
            data = original.read(item)
            if item.filename == "world.json":
                state = json.loads(data)
                s = state["Singletons"]
                s["DayNightCycle"]["DayProgress"] = .96875
                runtime = s["WildfireRuntime"]
                lines = runtime["Snapshot"].splitlines()
                owned = lines[1].split("\t")
                raw = bytearray(base64.b64decode(owned[1], validate=True))
                changed = set()
                for i, line in enumerate(lines):
                    r = line.split("\t")
                    if r[0] != "ASH" or int(r[1]) not in DAYS:
                        continue
                    tile = int(r[1])
                    units = 1 if tile == WORKED else 3
                    grade = 5 if tile == TAINTED else 0
                    require(tile not in changed and int(r[3]) == units and int(r[4]) == (7 if tile == WORKED else 0),
                            "Unexpected initial deposit")
                    word = opening.air[tile]
                    require(word >> 9 & 63 == units + 8 * grade, "Wrong starting pile")
                    # Mirror the ledger change in the same packed transport cell.
                    struct.pack_into("<I", raw, 108 + 2 * len(opening.cells) + 4 * tile,
                                     word - ((units - 1) << 9))
                    r[3] = "1"
                    r[-2:] = [str(DAYS[tile])] * 2
                    lines[i] = "\t".join(r)
                    changed.add(tile)
                require(changed == DAYS.keys(), "Missing one of the three deposits")
                owned[1] = base64.b64encode(raw).decode()
                lines[1] = "\t".join(owned)
                runtime["Snapshot"] = "\n".join(lines)
                data = json.dumps(state, separators=(",", ":")).encode()
            copy.writestr(item, data)


def soil(state, tile):
    xy = tile % AREA
    terrain = state["TerrainMap"]["Voxels"]["Array"].split()
    levels = state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()
    slot = soil_slot(terrain[xy::AREA] + ["0"], tile // AREA)
    return float(levels[slot * AREA + xy])


def inspect(path, active, *, initial, renewed=False):
    state = singletons(path)
    reading = Reading(path, 128)
    require(reading.day == 222, "Wrong day")
    # Farmers can reach different beds by step 90. Only the three expired doses leave the settlement.
    expected = initial if active else initial - len(DAYS)
    count = total_ash(reading, stock(world(path)[1]))
    require(count == expected, f"Ash balance at {path.name} was {count}, expected {expected}")
    require(str(WORKED) in state["WildfireFertilizeDesignations"]["Maintained"].split(","), "Lost order")
    entries = {int(r[1]): list(map(int, r[2:])) for r in (line.split("\t") for line in
               state["WildfireRuntime"]["Snapshot"].splitlines()) if r[0] == "ASH"}
    if renewed:
        dose = entries[WORKED]
        require(dose[:3] == [1, 1, 7] and dose[-2:] == [222, 222] and
                reading.tick - 60 < dose[3] <= reading.tick, "Expected a new worked dose after step 30")
    for tile in DAYS:
        if active:
            dose = entries.get(tile, [])
            require(dose[:3] == [3 if tile == TAINTED else 1, 1, 7 if tile == WORKED else 0] and
                    dose[-2:] == [DAYS[tile]] * 2, "Wrong final dose or age")
        present = active or (renewed and tile == WORKED)
        expected = (41 if tile == TAINTED else 1) if present else 0
        require((tile in entries) == present and reading.air[tile] >> 9 & 63 == expected, "Ash disagrees with ledger")
    return reading.tick, reading.time, soil(state, TAINTED)


def audit(folder, source):
    check_archive(folder)
    package = check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    require(not any(m in log for m in ("SEASON failed", "Exception:", "Shader error", "ash_decay_failed")),
            "Native failure")
    mode = (folder / "ash-dawn").read_text()
    require(mode in ("last", "last-resume"), "Wrong ash trial")
    resume = mode == "last-resume"
    batches = re.findall(r"^wildfire_timberborn_changes_registered source=ash_day_decay count=(\d+)", log, re.M)
    require(batches == ([] if resume else ["3"]), "Missing or repeated final decay")
    initial = total_ash(Reading(source, 128), stock(world(source)[1]))
    start = inspect(folder / ("restored.timber" if resume else "queued.timber"), True, initial=initial)
    if resume:
        require(start == inspect(source, True, initial=initial), "State changed on reload")
    rows = [start] + [inspect(folder / f"soil-{i}.timber", False, initial=initial, renewed=i == 90)
                      for i in (1, 5, 30, 90)]
    require([t - start[0] for t, _, _ in rows] == [0, 1, 5, 30, 90], "Unexpected sample steps")
    levels = [level for _, _, level in rows]
    require(all(a > b for a, b in zip(levels, levels[1:])) and levels[-1] == 0,
            "Expected residual soil pollution followed by recovery")
    print("Fire tick, game tick, soil contamination", rows)
    return package, rows


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "compare":
        first, second = map(Path, sys.argv[2:])
        require((first / "ash-dawn").read_text() == "last" and (second / "ash-dawn").read_text() == "last-resume",
                "Expected an uninterrupted run and its reload")
        saved = first / "queued.timber"
        package, rows = audit(first, first / "copy" / (first.name + ".timber"))
        other, replay = audit(second, saved)
        require(package == other, "Different packages")
        for (tick, clock, level), (t, c, value) in zip(rows, replay):
            require((tick, clock) == (t, c) and abs(level - value) < 1e-6, "Soil replay changed")
    else:
        audit(*map(Path, sys.argv[1:]))
