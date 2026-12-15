"""Compare one primed Warden tank with plain water on the same five oaks."""
import argparse
import re
import tempfile
from pathlib import Path

from check import Reading, check_archive, require
from containment import hot, hot_frames, prepare, run, summarize
from delivery import apply_frame
from district import world
from foam import active, charges, check_trip, committed_ticks, verify_impacts
from grove import SITES, reserve
from incident import wind

START = 597
HORIZON = 100


def living_oaks(path):
    result = {}
    for e in world(path)["Entities"]:
        if e["Template"] != "Oak":
            continue
        components = e["Components"]
        pos = components["BlockObject"]["Coordinates"]
        cell = pos["X"] + 128 * pos["Y"] + 128 * 128 * pos["Z"]
        if cell in SITES and not components.get("LivingNaturalResource", {}).get("IsDead", False):
            result[cell] = e["Id"]
    require(len(result) == len(SITES), "Expected five living oaks")
    return result


def recorded_plan(parent, primed):
    check_archive(parent)
    start = parent / "fire-597.timber"
    require(reserve(start, 5) == 5 and charges(start) == (int(primed), []), "Unexpected initial water or foam")
    actor, target = active(parent / "fire-607.timber", primed)
    log = (parent / "game.log").read_text()
    # The plain trial added smoke to a private safety reader for eight steps.
    # This affects routing, not the simulator. Never treat it as a clean travel control.
    haze = re.findall(r"^WARDEN_HAZE revision=(\d+) cell=(\d+) target=(\d+)", log, re.M)
    require(haze == ([] if primed else [("83", "286272", "269248")]), "Unexpected safety observation")
    ticks = committed_ticks(log)
    sites = check_trip(log, actor, target, SITES, primed=primed)
    verify_impacts(parent, log, ticks, sites)
    expected = [612, 615, 625, 635, 647] if primed else [612, 624, 634, 646, 658]
    require(ticks == expected, "Changed Warden schedule")
    rows = re.findall(r"^WARDEN tick=(\d+) staff=1 stock=(\d+) fetching=False phase=Returning loaded=False reason=Applied ", log, re.M)
    spent = ticks[1:] if primed else ticks
    require([(int(t), int(stock)) for t, stock in rows] == list(zip(spent, range(4, -1, -1))),
            "Unmatched station draw")
    return actor, [(t - START, cell) for t, cell in zip(ticks, sites)]


def schedules(foam, water):
    require(len(foam) == len(water) == 5 and foam[0] == water[0], "Different opening spray")
    require(all(sorted(site for _, site in plan) == sorted(SITES) for plan in (foam, water)),
            "Different oak targets")
    # Withhold only the fifth plain tank. No change to previous targets or timing.
    # For an equal-water comparison independent of travel, remove just the
    # follow-up. The first impact applies the same water input with either nozzle.
    return {"foam": foam, "water": water, "four": water[:4], "omit": foam[:1] + foam[2:]}


def trial(primed, plain):
    actor, foam = recorded_plan(primed, True)
    other_actor, water = recorded_plan(plain, False)
    require(actor == other_actor, "Changed Warden")
    source = plain / "fire-597.timber"
    start = Reading(source, 128)
    trees = living_oaks(source)
    weather = wind(source)
    for parent in (primed, plain):
        first = parent / source.name
        state = Reading(first, 128)
        require(state.tick == start.tick == START and state.time == start.time and state.phase == start.phase and
                state.seed == start.seed and state.cells == start.cells and state.air == start.air,
                "Different ignition fields or clocks")
        require(all(wind(parent / f"fire-{t}.timber") == weather for t in (597, 607, 637, 697)),
                "Wind changed during the comparison")
        require(living_oaks(first) == trees == living_oaks(parent / "end.timber"), "Oak identity or survival changed")
    before = [Reading(parent / "fire-607.timber", 128) for parent in (primed, plain)]
    require(before[0].air == before[1].air and before[0].cells == before[1].cells,
            "Safety test changed the simulated field before the opening spray")
    print("Plain trip used a temporary smoke detour. Compare fixed impacts only.")
    return source, start.seed, HORIZON, schedules(foam, water)


def compare_live(folder, name, parent):
    reference = dict(hot_frames(folder / f"hot-{name}.txt", HORIZON))
    ticks = [int(t) for t in re.findall(r"^INCIDENT tick=(\d+) ", (parent / "game.log").read_text(), re.M)]
    observed = [t for t in ticks if START <= t <= START + HORIZON]
    expected = list(range(START, START + HORIZON + 1))
    require(observed in (expected, [t for t in expected if t != 638]),
            "Unexpected gaps in the two recorded controls")
    cells = [0] * (128 * 128 * 33)
    with (parent / "fire-cells.bin").open("rb") as stream:
        for tick in ticks:
            if tick > START + HORIZON:
                break
            apply_frame(stream, cells, tick)
            if tick in (597, 607, 637, 697):
                require(Reading(parent / f"fire-{tick}.timber", 128).cells == tuple(cells), "Changed checkpoint")
            if tick > START:
                require(hot(cells) == reference[tick - START], f"{name} hot cells diverged at {tick}")
    print(name, "matched", len(observed) - 1, "steps after ignition. Missing", sorted(set(expected) - set(observed)))
    return reference


def verify_controls(folder, primed, plain, plans):
    foam = compare_live(folder, "foam", primed)
    water = compare_live(folder, "water", plain)
    four = dict(hot_frames(folder / "hot-four.txt", HORIZON))
    omit = dict(hot_frames(folder / "hot-omit.txt", HORIZON))
    for a, b, change in [(foam, water, plans["foam"][1]), (water, four, plans["water"][-1]),
                         (foam, omit, plans["foam"][1])]:
        age, cell = change
        require(all(a[i] == b[i] for i in range(1, age)), "Diverged before the extra shot")
        require(b[age][cell] >> 13 and not a[age].get(cell, 0) >> 13, "Expected the extra shot to quench its oak")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("package", "primed", "plain"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    case = trial(args.primed, args.plain)
    folder = Path(tempfile.mkdtemp(prefix="wildfire-primer-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, "primer", case)
    run(folder, args.package.resolve())
    verify_controls(folder, args.primed, args.plain, case[3])
    summarize(folder, "primer", case)


if __name__ == "__main__":
    main()
