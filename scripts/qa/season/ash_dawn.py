"""Check a day-boundary save with two loose deposits due and a worked plot nearby."""
import json
import re
from pathlib import Path
import sys
from zipfile import ZipFile

from check import Reading, check_archive, check_package, digest, require
from scar import size

PARENT = "559278d54b71f61228efb116c93b9f541987be5651d9042db4b5640b7ab835d9"
DUE = {269120: 2, 269121: 3}
WORKED = 271296
CLEAN, TAINTED = (x + 128 * (69 + 128 * 16) for x in (63, 66))


def prepare(source, output):
    require(digest(source) == PARENT, "Expected day 220 of the four marked plots")
    with ZipFile(source) as original, ZipFile(output, "x") as copy:
        for item in original.infolist():
            data = original.read(item)
            if item.filename == "world.json":
                world = json.loads(data)
                state = world["Singletons"]
                state["DayNightCycle"]["DayProgress"] = 0.96875
                runtime = state["WildfireRuntime"]
                lines = runtime["Snapshot"].splitlines()
                changed = []
                for i, line in enumerate(lines):
                    row = line.split("\t")
                    if row[0] == "ASH" and int(row[1]) in DUE:
                        # Age the original two piles to the eve of their first loss.
                        lines[i] = "\t".join(row[:-2] + ["206", "206"])
                        changed.append(int(row[1]))
                require(sorted(changed) == sorted(DUE), "Missing loose deposits")
                runtime["Snapshot"] = "\n".join(lines)
                data = json.dumps(world, separators=(",", ":")).encode()
            copy.writestr(item, data)


def singletons(path):
    with ZipFile(path) as save:
        return json.loads(save.read("world.json"))["Singletons"]


def inspect(path, settled):
    reading = Reading(path, 128)
    state = singletons(path)
    rows = {int(row[1]): list(map(int, row[2:])) for row in
            (line.split("\t") for line in state["WildfireRuntime"]["Snapshot"].splitlines()) if row[0] == "ASH"}
    require(reading.day == 221, "Wrong day")
    require(str(WORKED) in state["WildfireFertilizeDesignations"]["Maintained"].split(","), "Lost field order")
    expected = {WORKED: (1, 0, 7, 219), CLEAN: (3, 0, 0, 220), TAINTED: (3, 5, 0, 220)}
    for index, strength in DUE.items():
        expected[index] = (strength - int(settled), 0, 0, 221 if settled else 206)
    for index, (units, grade, source, day) in expected.items():
        packed = (reading.air[index] >> 9) & 63
        require(packed == units + 8 * grade, f"Wrong transport at {index}: {packed}")
        row = rows[index]
        require(row[:3] == [3 if grade else 1, units, source] and row[-1] == day,
                f"Wrong age or source at {index}: {row}")
    return reading.tick


def audit(folder, source=None):
    check_archive(folder)
    package = check_package(folder, "SeasonObserver")
    if source is not None:
        require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Input changed")
    log = (folder/"game.log").read_text()
    require(not any(m in log for m in ("SEASON failed", "Exception:", "Shader error", "ash_decay_failed")),
            "Native failure")
    mode = (folder/"ash-dawn").read_text()
    require(mode in ("queue", "resume"), "Unknown trial")
    resume = mode == "resume"
    batches = re.findall(r"^wildfire_timberborn_changes_registered source=ash_day_decay count=(\d+)", log, re.M)
    require(batches == ([] if resume else ["2"]), "Missing or repeated decay batch")
    before = inspect(folder/("restored.timber" if resume else "queued.timber"), False)
    if resume:
        require(source is not None and before == inspect(source, False), "Advanced on paused reload")
    after = inspect(folder/"settled.timber", True)
    require(after == before + 5, "Wrong number of fire steps")
    size(folder/"field.png")
    print("Checked ash from tick", before, "to", after)
    return package


def compare(original, resumed):
    require((original/"ash-dawn").read_text() == "queue" and (resumed/"ash-dawn").read_text() == "resume",
            "Expected queue then resume")
    first = audit(original)
    second = audit(resumed, original/"queued.timber")
    require(first == second and digest(original/"steam-build.json") == digest(resumed/"steam-build.json"),
            "Different game or player package")
    for prior, later in (("queued", "restored"), ("settled", "settled")):
        a = singletons(original/(prior+".timber"))
        b = singletons(resumed/(later+".timber"))
        for key in ("WildfireRuntime", "WildfireFertilizeDesignations", "DayNightCycle"):
            require(a[key] == b[key], f"{key} changed at {later}")
    print("Same fire state, fertilizer orders and clock before and after decay")


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
