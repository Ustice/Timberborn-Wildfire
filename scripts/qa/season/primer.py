"""Compare one primed Warden tank with plain water on the same five oaks."""
import argparse
import re
import tempfile
from pathlib import Path

from check import Reading, check_archive, check_player, digest, require
from containment import hot, hot_frames, prepare, run, summarize
from delivery import apply_frame
from district import world
from foam import active, charges, check_trip, complete, trip_ticks, verify_impacts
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


def paired_arm(parent, log):
    arm = (parent / "warden-pair").read_text()
    require(arm in ("plain", "primed"), "Unknown comparison arm")
    primed = arm == "primed"
    require((parent / "warden-foam").exists() == primed and log.count("FOAM supplied=1") == int(primed),
            "Unmatched cartridge supply")
    require(not any((parent / name).exists() for name in (
        "warden-haze", "foam-batch", "primed.timber", "second.timber", "foam.png", "tainted-oaks",
        "reverse-wind", "injure-warden", "repeat-grove", "season-clock")) and "WARDEN_HAZE" not in log,
        "Unexpected intervention during the comparison")
    return primed


def package(folder):
    return check_player(folder) if (folder / "player-package.json").exists() else None


def same_build(left, right):
    for file in ("Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll", "ComputeShaders/wildfire_compute_mac"):
        require(digest(left / file) == digest(right / file), f"Different gameplay builds at {file}")


def matched_plan(parent, log):
    primed = paired_arm(parent, log)
    package(parent)
    _, plan = recorded_plan(parent, primed, log, matched=True)
    return plan


def spray_stops(log, ticks, sites):
    # Navigation access can be a different tile. Match the last physical
    # observation before each discharge to that target and that step.
    require(len(ticks) == len(sites) == 2, "Expected foam and one follow-up")
    samples = {}
    for step, cell, actual in re.findall(
            r"^SPRAY_POSITION tick=(\d+) cell=(\d+) approach=\(.+?\) physical=(\(.+?\)) access=", log, re.M):
        samples[int(step), int(cell)] = actual
    positions = []
    for tick, site in zip(ticks, sites):
        key = tick - 1, site
        require(key in samples, "Missing physical observation before spray")
        positions.append(samples[key])
    return positions


def approach_save(parent):
    # Older pairs reached the fire later and only saved at age ten.
    early = parent / "approach.timber"
    return early if early.exists() else parent / "fire-607.timber"


def station_draws(log, spent):
    rows = re.findall(r"^WARDEN tick=(\d+) staff=1 stock=(\d+) fetching=(\w+) phase=(\w+) "
                      r"loaded=(\w+) reason=(\w+) ", log, re.M)
    applied = [(int(t), int(stock)) for t, stock, fetching, phase, loaded, reason in rows
               if (fetching, phase, loaded, reason) == ("False", "Returning", "False", "Applied")]
    require(len(spent) in (4, 5, 6) and applied == list(zip(spent, (4, 3, 2, 1, 0, 4))),
            "Unmatched station draw")
    if len(spent) == 6:
        # Prove the extra tank came from a real delivery while the fire was live.
        refill = [state for t, *state in rows if spent[4] < int(t) < spent[5]]
        require(refill[:3] == [
            ["0", "True", "Idle", "False", "NoWater"],
            ["5", "False", "Fetching", "False", "None"],
            ["4", "False", "Approaching", "True", "None"],
        ], "Missing mid-fire refill")


def recorded_plan(parent, primed, log, *, matched):
    start = parent / "fire-597.timber"
    require(reserve(start, 5) == 5 and charges(start) == (int(primed), []), "Unexpected initial water or foam")
    before = approach_save(parent)
    early = before.name == "approach.timber"
    require(matched or not early, "Unexpected early save")
    ticks = trip_ticks(parent, log)
    step = 600 if early else 607
    require(ticks and step < ticks[0] and Reading(before, 128).tick == step, "Missing pre-spray checkpoint")
    require(ticks == sorted(ticks), "Discharges out of order")
    actor, target = active(before, primed)
    require(reserve(before, 5) == 4, "Expected one loaded tank")
    # The historical plain trial added smoke to a private safety reader for eight steps.
    # This affects routing, not the simulator. Never treat it as a clean travel control.
    haze = re.findall(r"^WARDEN_HAZE revision=(\d+) cell=(\d+) target=(\d+)", log, re.M)
    require(haze == ([] if primed or matched else [("83", "286272", "269248")]), "Unexpected safety observation")
    # Plain water can need a sixth shot if the first oak reignites.
    # verify_impacts requires a fresh flame and a wet quench on both visits.
    repeat = early and not primed and len(ticks) == 6
    targets = (*SITES, target) if repeat else SITES
    sites = check_trip(log, actor, target, targets, primed=primed, ticks=ticks)
    verify_impacts(parent, log, ticks, sites)
    if primed:
        positions = spray_stops(log, ticks[:2], sites[:2])
        print("Physical positions observed before foam and water", *positions)
    expected = [612, 615, 625, 635, 647] if primed else [612, 624, 634, 646, 658]
    if matched:
        require(START < ticks[0] and ticks[-1] <= START + HORIZON, "Spray outside measured window")
    else:
        require(ticks == expected, "Changed Warden schedule")
    station_draws(log, ticks[1:] if primed else ticks)
    if early:
        complete(parent)
    return actor, [(t - START, cell) for t, cell in zip(ticks, sites)]


def schedules(foam, water):
    require(len(foam) == 5 and len(water) in (5, 6) and foam[0] == water[0], "Different opening spray")
    water_sites = [*SITES, water[0][1]] if len(water) == 6 else SITES
    require(sorted(site for _, site in foam) == sorted(SITES) and
            sorted(site for _, site in water) == sorted(water_sites),
            "Different oak targets")
    # Cap plain water at four tanks. No change to previous targets or timing.
    # For an equal-water comparison independent of travel, remove just the
    # follow-up. The first impact applies the same water input with either nozzle.
    return {"foam": foam, "water": water, "four": water[:4], "omit": foam[:1] + foam[2:]}


def approach(path, actor):
    components, = [e["Components"] for e in world(path)["Entities"] if e["Id"] == actor]
    trip = components["Wildfire.WardenExecutor"]
    # Each copy creates a station with a new ID. Match the actual walk and
    # the time spent on it, including any intermediate detour destination.
    return (components["Character"]["Position"], components["Walker"],
            trip["Hours"], trip["Phase"], trip["Approach"], trip["Destination"])


def trial(primed, plain):
    matched = (primed / "warden-pair").exists()
    require(matched == (plain / "warden-pair").exists(), "Mixed historical and matched trials")

    def read(parent, expect_foam):
        check_archive(parent)
        log = (parent / "game.log").read_text()
        if matched:
            require(paired_arm(parent, log) == expect_foam, "Reversed comparison arms")
        return recorded_plan(parent, expect_foam, log, matched=matched)

    if matched:
        require(world(primed / "copy" / (primed.name + ".timber")) == world(plain / "copy" / (plain.name + ".timber")),
                "Different starting settlements")
        require(package(primed) == package(plain), "Different player packages")
        same_build(primed / "probe", plain / "probe")
    actor, foam = read(primed, True)
    other_actor, water = read(plain, False)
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
    paths = [approach_save(parent) for parent in (primed, plain)]
    before = [Reading(path, 128) for path in paths]
    require(before[0].air == before[1].air and before[0].cells == before[1].cells,
            "Safety test changed the simulated field before the opening spray")
    plans = schedules(foam, water)
    if matched:
        a, b = before
        require((a.tick, a.phase, a.time, a.seed) == (b.tick, b.phase, b.time, b.seed)
                and all(wind(path) == weather for path in paths), "Different approach clocks or weather")
        require(approach(paths[0], actor) == approach(paths[1], actor), "Changed loaded approach")
        for name in ("foam", "water"):
            print(name, "observed shot ages", [age for age, _ in plans[name]])
    else:
        print("Plain trip used a temporary smoke detour. Compare fixed impacts only.")
    return source, start.seed, HORIZON, plans


def compare_live(folder, name, parent):
    reference = dict(hot_frames(folder / f"hot-{name}.txt", HORIZON))
    ticks = [int(t) for t in re.findall(r"^INCIDENT tick=(\d+) ", (parent / "game.log").read_text(), re.M)]
    observed = [t for t in ticks if START <= t <= START + HORIZON]
    expected = list(range(START, START + HORIZON + 1))
    historical_gap = not (parent / "warden-pair").exists() and observed == [t for t in expected if t != 638]
    require(observed == expected or historical_gap, "Unexpected gaps in the two recorded controls")
    cells = [0] * (128 * 128 * 33)
    with (parent / "fire-cells.bin").open("rb") as stream:
        for tick in ticks:
            if tick > START + HORIZON:
                break
            apply_frame(stream, cells, tick)
            if tick == 600 and (parent / "approach.timber").exists():
                require(Reading(parent / "approach.timber", 128).cells == tuple(cells), "Changed approach")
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
    for a, b, change in [(foam, water, plans["foam"][1]), (water, four, plans["water"][4]),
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
    if package(args.primed) is not None:
        same_build(args.primed / "probe", args.package)
    folder = Path(tempfile.mkdtemp(prefix="wildfire-primer-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, "primer", case)
    run(folder, args.package.resolve())
    verify_controls(folder, args.primed, args.plain, case[3])
    summarize(folder, "primer", case)


if __name__ == "__main__":
    main()
