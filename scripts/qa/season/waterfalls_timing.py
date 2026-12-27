"""Compare the same Warden dose before, during and after spread in the Waterfalls stand."""
import argparse
import tempfile
from pathlib import Path

from check import Reading, player_steps, require
from containment import hot_frames, idle, prepare, run, same_build, summarize
from cooling import audit, check_elapsed, projection
from district_weather import read_wind
from player_receipt import check_build
from waterfalls import compare_posts, first_new_tile

END = 60


def schedules(start, root, spread, shots):
    first = min(shots)
    require(start < spread - 2 and spread < first <= END and shots[first][1] == root,
            "Need a checkpoint before spread and a later first spray on the ignition cell")
    plans = {"0": []}
    for tick in (spread - 2, spread - 1, spread, first):
        delay = tick - start
        plans[str(delay)] = [(delay, root)]
    plans["recorded"] = [(t - start, cell) for t, (_, cell) in shots.items() if t <= END]
    return plans


def check_wind(start, recordings):
    # A new weather roll after the replay window does not affect these doses.
    samples = set()
    for folder, steps in recordings:
        weather = read_wind((folder / "wind.tsv").read_text(), steps, held=False)
        samples.update(weather[t] for t in range(start, END + 1))
    require(len(samples) == 1, "Different or changing wind during replay")


def trial(paused, active, package):
    source = paused / "copy" / (paused.name + ".timber")
    control, treated = (audit(folder, source) for folder in (paused, active))
    compare_posts(paused, active, control, treated)
    builds = [check_build(f, (f / "game.log").read_text()) for f in (paused, active)]
    require(builds[0] == builds[1], "Different Steam builds or active mods")
    same_build(active / "probe", package)

    # The paused setup already contains the station in Timberborn, but its road
    # does not participate in heat exchange until the next material import.
    save = active / "post-field.timber"
    opening = Reading(active / "opening.timber", 128)
    state = Reading(save, 128)
    observed = player_steps(active)
    shots, steps = treated
    require(state.seed == opening.seed, "Station checkpoint changed seed")
    check_elapsed(opening, state, [(update, t) for update, t in observed if t <= state.tick])
    require(state.tick in steps and projection(state) == steps[state.tick] == control[1][state.tick],
            "Checkpoint does not match both observed fields")
    roots = [i for i, cell in enumerate(state.cells) if cell >> 13]
    require(len(roots) == 1, "Expected a single burning pine")
    update = first_new_tile(opening.cells, steps, observed)
    require(update is not None, "No spread to another tile")
    spread = dict(observed)[update]
    plans = schedules(state.tick, roots[0], spread, shots)
    check_wind(state.tick, [(paused, control[1]), (active, steps)])
    print("Checkpoint fire step", state.tick, "spread", spread, "first water", min(shots))
    return (save, state.seed, END - state.tick, plans), {"0": control[1], "recorded": steps}


def verify_controls(folder, horizon, controls):
    for name, steps in controls.items():
        for age, replay in hot_frames(folder / f"hot-{name}.txt", horizon):
            tick = END - horizon + age
            native = {i: cell for i, (cell, _) in steps[tick].items() if cell & 0xe0f0}
            require(native == replay, f"{name} hot field diverged at step {tick}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("package", "paused", "active"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    idle()
    case, controls = trial(args.paused, args.active, args.package)
    folder = Path(tempfile.mkdtemp(prefix="wildfire-waterfalls-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, "waterfalls", case)
    run(folder, args.package.resolve())
    verify_controls(folder, case[2], controls)
    summarize(folder, "waterfalls", case)


if __name__ == "__main__":
    main()
