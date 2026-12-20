"""Follow three deposits through a save between native upper-pool washouts."""
from pathlib import Path
import re
import sys

from ash_dawn import singletons
from check import Reading, check_archive, check_package, digest, require

AREA = 128 * 128
POOLS = (67 + 59 * 128, 67 + 60 * 128, 68 + 61 * 128)
CELLS = tuple(i + AREA * 14 for i in POOLS)
DOSES = (2, 1, 3)
GRADES = (5, 0, 7)


def water(state, count):
    columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()

    def read(i, floor):
        depth, concentration, overflow, base, _ = columns[i].split(":")
        require(int(base) == floor and float(depth) > .35, "Pool missing or too shallow")
        return (float(depth) + float(overflow)) * float(concentration)

    lower = sum(read(i, 2) for i in POOLS)
    upper = [read(i + AREA, 14) for i in POOLS]
    require(lower < .0001, "Runoff entered the underground river")
    # Allow for flow and water use between checkpoints. The receipt
    # check compares the exact delivered volumes before redistribution.
    require(abs(sum(upper[:2]) - (.04 if count else 0)) < .001, "Wrong pollution in the connected pool")
    if count:
        require(min(upper[:2]) > 0, "No flow between connected cells")
    require(abs(upper[2] - (.06 if count == 6 else 0)) < .001, "Wrong pollution in the separate pool")
    return upper


def inspect(path, count):
    state = singletons(path)
    reading = Reading(path, 128)
    cursor = state.get("WildfireAshWashout")
    require(reading.day == 216, "Unexpected day")
    if not count:
        require(not cursor, "Expected clean start")
    else:
        require(cursor["LastCell"] == CELLS[(2, 3, 6).index(count)], "Wrong washout cursor")
    remaining = {i: (n, g) for i, n, g, cutoff in zip(CELLS, DOSES, GRADES, (2, 3, 6)) if count and cutoff > count}
    entries = {int(r[1]): (int(r[2]), int(r[3])) for r in (s.split("\t") for s in
               state["WildfireRuntime"]["Snapshot"].splitlines()) if r[0] == "ASH"}
    require(entries == {i: (3 if g else 1, n) for i, (n, g) in remaining.items()}, "Wrong ash ledger")
    for i in CELLS:
        n, g = remaining.get(i, (0, 0))
        require(reading.air[i] >> 9 & 63 == n + 8 * g, "Wrong packed ash")
    levels = water(state, count)
    print(path.name, reading.tick, cursor, levels)
    return reading.tick, cursor, levels


def audit(folder, source):
    check_archive(folder)
    package = check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Input changed")
    mode = (folder / "runoff").read_text()
    require(mode in ("start", "resume"), "Unexpected trial")
    resume = mode == "resume"
    log = (folder / "game.log").read_text()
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
    ticks = [t for t, _, _ in stages]
    require([t - ticks[0] for t in ticks] == [0, 1, 2, 7], "Interrupted washout sequence")
    require([cursor["LastDoseTick"] for _, cursor, _ in stages] == [ticks[0], ticks[0], ticks[2], ticks[2]],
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
        package, stages = audit(first, first / "copy" / (first.name + ".timber"))
        other, resumed = audit(second, first / "removed-2.timber")
        require(package == other, "Player packages differ")
        require((first / "steam-build.json").read_bytes() == (second / "steam-build.json").read_bytes(),
                "Game builds differ")
        for (tick, cursor, water_a), (t, c, water_b) in zip(stages, resumed):
            require((tick, cursor) == (t, c), "Changed washout timing or order")
            require(all(abs(a - b) < 1e-5 for a, b in zip(water_a, water_b)), "Changed pollution after reload")
    else:
        audit(*map(Path, sys.argv[1:]))
