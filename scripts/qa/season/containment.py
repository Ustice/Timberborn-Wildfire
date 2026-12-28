"""Branch at a real ignition or mid-fire save. Match the live controls before comparing schedules."""
import argparse
import csv
import hashlib
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from statistics import median

from check import Reading, check_archive, digest, require
from delivery import apply_frame
from district import district, world
from incident import wind
from warden_sprays import committed_ticks, receipts

ROOT = Path(__file__).resolve().parents[3]
PINE = 11184
AGES = (0, 9, 11, 13, 15, 17)
COUNT = 128


def pine(wet, dry):
    for folder, expected in [(wet, [(13, "34,23,4")]), (dry, [])]:
        trial = district(folder, "prepared")
        require([p for p in trial.pours if p[0] <= 60] == expected, "Changed bucket schedule")
    source = wet / "fire-16320.timber"
    other = dry / source.name
    a, b = Reading(source), Reading(other)
    require(a.tick == b.tick == 16320 and a.cells == b.cells and a.air == b.air and
            a.seed == b.seed and wind(source) == wind(other),
            "Unmatched ignition controls")
    require([i for i, c in enumerate(a.cells) if c >> 13] == [PINE], "Expected a single burning pine")
    plans = {str(age): [(age, PINE)] if age else [] for age in AGES}
    return source, a.seed, 60, plans


def follow_up(wet, trial, *, window=False):
    source, seed, horizon, fixed = trial
    entities = world(wet / "fire-16330.timber")["Entities"]
    paths = [e["Components"]["BlockObject"]["Coordinates"] for e in entities if e["Template"] == "Path"]
    require({"X": 36, "Y": 23, "Z": 4} in paths, "Missing crossing path")
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    require(bell["Components"]["BlockObject"]["Coordinates"] == {"X": 38, "Y": 15, "Z": 4}, "Changed bell position")
    duties = [e["Components"]["Wildfire.BorrowedDutyExecutor"] for e in entities
              if "Wildfire.BorrowedDutyExecutor" in e["Components"]]
    require(len(duties) == 3 and all(d["Approach"] == {"X": 36.5, "Y": 4, "Z": 23.5} and
                                     d["FireCell"] == PINE for d in duties), "Changed volunteer approach")
    approach = 36 + 50 * 23 + 2500 * 4
    station = 38 + 50 * 15 + 2500 * 4
    plans = response_plans(fixed, f"path@{approach},{station}", window=window)
    return source, seed, horizon, plans


def response_plans(fixed, footing, *, window):
    # Vary only delivery opportunities. A short opening burst, a return
    # trip and a second shot followed by a refill can share this same path.
    plans = {"0": fixed["0"]}
    if window:
        starts = AGES[1:]
        offsets = ((), (3,), (3, 7), (12,), (12, 22), (3, 13))
    else:
        starts = (13,)
        offsets = ((), (1,), (3,), (7,), (11,), (1, 3), (3, 7))
    for first in starts:
        for gaps in offsets:
            times = [first + delay for delay in gaps]
            name = "+".join(map(str, (first, *times)))
            plans[name] = fixed[str(first)] + [(age, footing) for age in times]
    return plans


def oaks(folder):
    check_archive(folder)
    source = folder / "fire-637.timber"
    state = Reading(source, 128)
    require(state.tick == 637 and sum(c >> 13 != 0 for c in state.cells) == 4, "Expected four burning oaks")
    log = (folder / "game.log").read_text()
    shots = receipts(log)
    ticks = committed_ticks(log)
    require(len(shots) == len(ticks) == 5 and len({s[0] for s in shots}) == 1 and
            all(s[3] == "Water" for s in shots), "Expected one Warden's five water shots")
    hits = [(t - state.tick, int(s[2])) for t, s in zip(ticks, shots)]
    require(hits == [(4, 269249), (17, 269248), (57, 269249), (67, 269121), (79, 269120)],
            "Expected the neighbour-first oak replay")
    require(all(wind(folder / name) == wind(source) for name in
                ["fire-647.timber", "fire-677.timber", "fire-737.timber", "end.timber"]), "Changing wind")
    return source, state.seed, 140, {"full": hits, "none": []}


def seeds(name):
    # The actual game's seed is a separate validation row, never a sample.
    return [int.from_bytes(hashlib.sha256(f"{name}-{i}".encode()).digest()[:4], "little")
            for i in range(COUNT)]


def prepare(folder, case, trial):
    source, seed, horizon, plans = trial
    snapshot = world(source)["Singletons"]["WildfireRuntime"]["Snapshot"]
    (folder / "field").write_text(snapshot)
    weather = wind(source)
    heading = weather["WindDirection"]
    (folder / "wind").write_text(f"{heading['X']} {heading['Y']} {weather['WindStrength']}")
    rolls = [seed, *seeds(case)]
    require(len(set(rolls)) == COUNT + 1, "Duplicate fire seed")
    with (folder / "plan").open("x") as plan:
        for roll in rolls:
            for name, hits in plans.items():
                print(roll, name, horizon, *(f"{age}:{cell}" for age, cell in hits), file=plan)


def idle():
    require(sys.platform == "darwin", "This editor check uses the Mac player package")
    lock = Path.home() / "Library/Application Support/Timberborn/WildfireQA/locks/build-deploy.lock"
    require(not lock.exists(), "Live QA lock held")
    for app in ["Unity", "Timberborn"]:
        require(subprocess.run(["pgrep", "-x", app]).returncode == 1, f"Cannot establish idle {app}")


def same_build(left, right):
    for file in ("Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll", "ComputeShaders/wildfire_compute_mac"):
        require(digest(left / file) == digest(right / file), f"Different gameplay builds at {file}")


def run(folder, package):
    run_editor(folder, package, "containment", "CONTAINMENT complete")


def run_editor(folder, package, harness, completion, **environment):
    idle()
    editor = os.getenv("WILDFIRE_UNITY_EXECUTABLE", "/Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity")
    managed = os.getenv("TIMBERBORN_MANAGED", str(Path.home() / "Library/Application Support/Steam/steamapps/common/Timberborn/Timberborn.app/Contents/Resources/Data/Managed"))
    build = folder / "build"
    bundle = package / "ComputeShaders/wildfire_compute_mac"
    require(bundle.is_file(), "Missing Mac compute bundle")
    subprocess.run(["dotnet", "build", str(ROOT / "scripts/qa" / harness), "-c", "Release", "-o", str(build),
                    f"-p:PlayerPackage={package}", f"-p:TimberbornManagedPath={managed}"], check=True)
    for name in ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"]:
        require(digest(build / name) == digest(package / "Scripts" / name), "Package assembly mismatch")
    print("Player DLL", digest(build / "Wildfire.Timberborn.dll"), "compute", digest(bundle), flush=True)
    idle()
    log = folder / "editor.log"
    subprocess.run([editor, "-batchmode", "-quit", "-projectPath", str(ROOT / "src/Wildfire.Unity/UnityBatchmodeProject"),
                    "-executeMethod", "Wildfire.Playground.NativeBenchRunner.Run", "-logFile", str(log)],
                   env={**os.environ, "TIMBERBORN_MANAGED": managed, "NATIVE_OUTPUT": str(folder),
                        "NATIVE_BENCH": str(build / "Wildfire.Timberborn.UnityTests.dll"), "COMPUTE_BUNDLE": str(bundle), **environment},
                   check=True)
    text = log.read_text()
    require(completion in text and not re.search("Exception:|error CS", text), "Editor run failed")


def hot_frames(path, horizon):
    rows = path.read_text().splitlines()
    require(len(rows) == horizon, "Missing reference steps")
    for age, line in enumerate(rows, 1):
        step, *points = line.split()
        values = {int(k): int(v) for k, v in (item.split(":") for item in points)}
        require(int(step) == age and len(values) == len(points) and all(v & 0xe0f0 for v in values.values()),
                "Invalid hot-cell trace")
        yield age, values


def hot(cells):
    return {i: word for i, word in enumerate(cells) if word & 0xe0f0}


def verify_pine(folder, wet, dry):
    for name, parent in [("13", wet), ("0", dry)]:
        with (parent / "fire-cells.bin").open("rb") as trace:
            cells = [0] * (50 * 50 * 33)
            apply_frame(trace, cells, 16320)
            for age, replay in hot_frames(folder / f"hot-{name}.txt", 60):
                apply_frame(trace, cells, 16320 + age)
                require(hot(cells) == replay, f"Pine {name} hot field diverged at {age}")


def verify_oaks(folder, parent):
    log = (parent / "game.log").read_text()
    readings = re.findall(r"^INCIDENT tick=(\d+) flames=(\d+) heat=(\d+) ", log, re.M)
    live = {int(t): (int(f), int(h)) for t, f, h in readings}
    for age, replay in hot_frames(folder / "hot-full.txt", 140):
        tick = 637 + age
        values = sum(w >> 13 != 0 for w in replay.values()), max((w >> 4 & 15 for w in replay.values()), default=0)
        require(live.get(tick) == values, f"Oak count or peak heat diverged at {tick}")
        if age in (10, 40, 100):
            saved = Reading(parent / f"fire-{tick}.timber", 128)
            require(saved.tick == tick and replay == hot(saved.cells), f"Oak hot field diverged at {tick}")


def compare_timing(age, controls, buckets):
    """Group by the first untreated spread, including the simultaneous update."""
    bins = {name: [0, 0] for name in ("before", "same", "later", "never")}
    require(len(controls) == len(buckets), "Missing bucket comparison")
    for control, bucket in zip(controls, buckets):
        require(control["seed"] == bucket["seed"], "Unpaired fire rolls")
        spread = control["firstSpread"]
        if 0 < spread < age:
            require(bucket["firstSpread"] == spread, "Spread changed before the scheduled bucket")
        if not spread:
            when = "never"
        elif spread < age:
            when = "before"
        elif spread == age:
            when = "same"
        else:
            when = "later"
        bins[when][0] += not bucket["firstSpread"]
        bins[when][1] += 1
    return {name: f"{contained}/{total}" for name, (contained, total) in bins.items() if total}


def compare_follow_up(previous, current, age):
    """Measure one extra opportunity against the same schedule without its last throw."""
    require(len(previous) == len(current), "Missing follow-up comparison")
    applied = rescued = lost = 0
    for old, new in zip(previous, current):
        require(old["seed"] == new["seed"], "Unpaired follow-up")
        if 0 < old["firstSpread"] < age:
            require(old["firstSpread"] == new["firstSpread"], "Spread changed before follow-up")
        if old["applied"] == new["applied"]:
            require(old == new, "Unused bucket changed the field outcome")
            continue
        require(new["applied"] == old["applied"] + 1, "Invalid extra dose count")
        require(old["lastFlame"] >= age - 1, "Throw after extinction")
        applied += 1
        rescued += old["remaining"] > 0 and new["remaining"] == 0
        lost += old["remaining"] == 0 and new["remaining"] > 0
    return applied, rescued, lost


def summarize(folder, case, trial):
    _, original, horizon, plans = trial
    with (folder / "results.csv").open() as stream:
        results = list(csv.DictReader(stream))
    rolls = seeds(case)
    expected = [(seed, name) for seed in [original, *rolls] for name in plans]
    require(len(set(rolls)) == COUNT and original not in rolls, "Recorded seed cannot enter the sample")
    require([(int(row["seed"]), row["case"]) for row in results] == expected,
            "Missing, reordered or duplicate comparisons")
    groups = {name: [] for name in plans}
    for row in results:
        name = row.pop("case")
        r = {key: int(value) for key, value in row.items()}
        require(0 <= r["applied"] <= len(plans[name]) and 0 <= r["lastFlame"] <= horizon and
                (r["remaining"] > 0) == (r["lastFlame"] == horizon), "Invalid delivery or final flame count")
        fixed = case == "pine" or (case == "waterfalls" and name != "recorded")
        if fixed and r["applied"] < sum(isinstance(cell, int) for _, cell in plans[name]):
            raise ValueError("Cannot score a missed bucket as a delivered dose")
        if r["seed"] == original:
            if case != "pine" or name in ("0", "13"):
                require(r["applied"] == len(plans[name]), "Lost recorded deliveries")
                print("Recorded seed", name, r)
        else:
            groups[name].append(r)
    for name, rows in groups.items():
        print(name, "of", COUNT, "no spread", sum(not r["firstSpread"] for r in rows),
              "out", sum(not r["remaining"] for r in rows), "median doses", median(r["applied"] for r in rows),
              "median burning cell-steps", median(r["flameSteps"] for r in rows),
              "median fuel bands spent", median(r["spent"] for r in rows))
    if case in ("pine", "waterfalls"):
        for name, rows in groups.items():
            if name == "recorded":
                print("All recorded opportunities used", sum(r["applied"] == len(plans[name]) for r in rows))
                compare_outcomes(rows, groups["0"])
            elif "+" in name:
                prior, age = name.rsplit("+", 1)
                stats = compare_follow_up(groups[prior], rows, int(age))
                print(name, "compared with", prior, "additional throws, extra fires out, extra fires still burning", stats)
            elif name != "0":
                print(name, "contained by timing of untreated spread", compare_timing(int(name), groups["0"], rows))
    elif case == "primer":
        for name, rows in groups.items():
            print(name, "all scheduled shots landed", sum(r["applied"] == len(plans[name]) for r in rows))
        for reference in ("water", "four", "omit"):
            print("Foam compared with", reference)
            compare_outcomes(groups["foam"], groups[reference])
    else:
        compare_outcomes(groups["full"], groups["none"])


def compare_outcomes(treated, baseline):
    for metric in ("flameSteps", "spent", "remaining"):
        delta = [b[metric] - a[metric] for a, b in zip(treated, baseline)]
        print(metric, "lower", sum(d > 0 for d in delta), "same", delta.count(0),
              "higher", sum(d < 0 for d in delta), "median reduction", median(delta))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Extracted Wildfire folder")
    modes = parser.add_subparsers(dest="case", required=True)
    wet = modes.add_parser("pine")
    wet.add_argument("wet", type=Path)
    wet.add_argument("dry", type=Path)
    options = wet.add_mutually_exclusive_group()
    options.add_argument("--response-window", action="store_true", help="Compare the same follow-up gaps after earlier and later arrivals")
    options.add_argument("--follow-up", action="store_true", help="Test more loaded volunteers on the same path")
    modes.add_parser("oaks").add_argument("replay", type=Path)
    args = parser.parse_args()
    trial = pine(args.wet, args.dry) if args.case == "pine" else oaks(args.replay)
    if args.case == "pine" and (args.follow_up or args.response_window):
        trial = follow_up(args.wet, trial, window=args.response_window)
    folder = Path(tempfile.mkdtemp(prefix=f"wildfire-{args.case}-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, args.case, trial)
    run(folder, args.package.resolve())
    if args.case == "pine":
        verify_pine(folder, args.wet, args.dry)
    else:
        verify_oaks(folder, args.replay)
    summarize(folder, args.case, trial)


if __name__ == "__main__":
    main()
