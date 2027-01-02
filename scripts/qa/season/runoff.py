"""Follow three deposits through a save between native upper-pool washouts."""
import math
from pathlib import Path
import re
import sys
from typing import NamedTuple

from ash_dawn import singletons
from check import Reading, check_archive, check_package, digest, player_steps, require
from fire_clock import Clock, check_clock
from player_receipt import check_build

AREA = 128 * 128
POOLS = (67 + 59 * 128, 67 + 60 * 128, 68 + 61 * 128)
CELLS = tuple(i + AREA * 14 for i in POOLS)
# Cell, units and contamination in washout order.
DEPOSITS = ((CELLS[0], 2, 5), (CELLS[1], 1, 0), (CELLS[2], 3, 7))
REMOVED = (2, 3, 6)


class Column(NamedTuple):
    depth: float
    concentration: float
    overflow: float

    @property
    def pollution(self):
        return (self.depth + self.overflow) * self.concentration


def water(state, count):
    columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()

    def read(i, floor):
        depth, concentration, overflow, base, _ = columns[i].split(":")
        column = Column(float(depth), float(concentration), float(overflow))
        require(all(math.isfinite(v) and v >= 0 for v in column) and column.concentration <= 1,
                "Invalid native column")
        require(int(base) == floor and column.depth > .35, "Pool missing or too shallow")
        return column

    river = tuple(read(i, 2) for i in POOLS)
    pools = tuple(read(i + AREA, 14) for i in POOLS)
    lower = sum(c.pollution for c in river)
    upper = [c.pollution for c in pools]
    require(lower < .0001, "Runoff entered the underground river")
    # Allow for flow and water use between checkpoints. The receipt
    # check compares the exact delivered volumes before redistribution.
    require(abs(sum(upper[:2]) - (.04 if count else 0)) < .001, "Wrong pollution in the connected pool")
    if count:
        require(min(upper[:2]) > 0, "No flow between connected cells")
    require(abs(upper[2] - (.06 if count == 6 else 0)) < .001, "Wrong pollution in the separate pool")
    return river + pools


def compare_water(before, after):
    # Native flow can round differently after restarting. Compare each layer
    # separately, since a change of depth can mask a change in concentration.
    for i, (left, right) in enumerate(zip(before, after, strict=True)):
        tile = POOLS[i % len(POOLS)]
        floor = 2 if i < len(POOLS) else 14
        require(all(abs(a - b) < 1e-5 for a, b in zip(left, right)) and
                abs(left.pollution - right.pollution) < 1e-5,
                f"Changed water after reload at tile {tile}, floor {floor}: {left} vs {right}")


def check_ash(snapshot, air, count):
    # These are the only deposits in this settlement. A debit must remove
    # both the ledger entry and the packed ash, including its contamination.
    remaining = DEPOSITS[REMOVED.index(count) + 1:] if count else ()
    ledger = sorted(tuple(map(int, line.split("\t")[1:]))
                    for line in snapshot.splitlines() if line.startswith("ASH\t"))
    expected = [(cell, 3 if grade else 1, units, 0) for cell, units, grade in remaining]
    require([row[:4] for row in ledger] == expected, "Wrong loose ash ledger")
    packed = {i: word >> 9 & 63 for i, word in enumerate(air) if word & (63 << 9)}
    require(packed == {cell: units + 8 * grade for cell, units, grade in remaining}, "Wrong packed ash")
    return ledger


class Stage(NamedTuple):
    clock: Clock
    cursor: dict | None
    columns: tuple[Column, ...]
    ash: list[tuple[int, ...]]


def inspect(path, count):
    state = singletons(path)
    reading = Reading(path, 128)
    cursor = state.get("WildfireAshWashout")
    require(reading.day == 216, "Unexpected day")
    if not count:
        require(not cursor, "Expected clean start")
    else:
        require(cursor["LastCell"] == CELLS[REMOVED.index(count)], "Wrong washout cursor")
    ash = check_ash(state["WildfireRuntime"]["Snapshot"], reading.air, count)
    columns = water(state, count)
    print(path.name, reading.tick, cursor, [c.pollution for c in columns[len(POOLS):]])
    return Stage(Clock(reading.tick, reading.phase, reading.time), cursor, columns, ash)


def audit(folder, source, *, recorded=True):
    check_archive(folder)
    package = check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Input changed")
    mode = (folder / "runoff").read_text()
    require(mode in ("start", "resume"), "Unexpected trial")
    resume = mode == "resume"
    log = (folder / "game.log").read_text()
    build, _ = check_build(folder, log)
    require(recorded or build["mod"] == "0.1.0.137", "Missing player completion trace")
    require(not any(m in log for m in ("SEASON failed", "Exception:", "Shader error", "washout disabled")),
            "Native failure")
    receipts = re.findall(r"^RUNOFF count=(\d+) volume=(\S+)", log, re.M)
    rows = [(2, .04), (3, .04), (6, .10)] if not resume else [(3, 0), (6, .06)]
    require(len(receipts) == len(rows), "Missing or duplicate ash debit")
    for (c, v), (n, dose) in zip(receipts, rows):
        require(int(c) == n and abs(float(v) - dose) < 1e-6, "Unexpected ash debit or contamination")
    first = inspect(source, 2 if resume else 0)
    if resume:
        require(inspect(folder / "restored.timber", 2) == first, "Runoff changed on paused reload")
    stages = [inspect(folder / f"removed-{n}.timber", n) for n, _ in rows]
    if resume:
        stages.insert(0, first)
    stages.append(inspect(folder / "settled.timber", 6))
    clocks = [stage.clock for stage in stages]
    check_clock(first.clock, clocks, player_steps(folder) if recorded else None)
    ticks = [clock.tick for clock in clocks]
    require([t - ticks[0] for t in ticks] == [0, 1, 2, 7], "Interrupted washout sequence")
    require([stage.cursor["LastDoseTick"] for stage in stages] == [ticks[0], ticks[0], ticks[2], ticks[2]],
            "Warning clock must only advance on contaminated doses")
    warnings = re.findall(r"^wildfire_timberborn_ash_runoff_warning cell_index=(\d+)", log, re.M)
    require(warnings == ([] if resume else [str(CELLS[0])]), "Missing or repeated runoff warning")
    return package, stages


if __name__ == "__main__":
    if sys.argv[1] == "check":
        inspect(Path(sys.argv[3]), 2 if sys.argv[2] == "resume" else 0)
    elif sys.argv[1] == "compare":
        first, second = map(Path, sys.argv[2:])
        require((first / "runoff").read_text() == "start" and (second / "runoff").read_text() == "resume",
                "Expected the original run and its reload")
        # Neither .137 archive retains the event file. New runs require both.
        recorded = any((folder / "player-dispatch.tsv").exists() for folder in (first, second))
        package, stages = audit(first, first / "copy" / (first.name + ".timber"), recorded=recorded)
        other, resumed = audit(second, first / "removed-2.timber", recorded=recorded)
        if not recorded:
            print("Historical comparison of saves only, no fire completion traces")
        require(package == other, "Player packages differ")
        require((first / "steam-build.json").read_bytes() == (second / "steam-build.json").read_bytes(),
                "Game builds differ")
        for before, after in zip(stages, resumed):
            require(before.clock == after.clock and before.cursor == after.cursor, "Changed washout timing or order")
            require(before.ash == after.ash, "Changed ash history after reload")
            compare_water(before.columns, after.columns)
    else:
        audit(*map(Path, sys.argv[1:]))
