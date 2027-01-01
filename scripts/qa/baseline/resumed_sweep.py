"""Measure or compare packaged replays of a colony already running Wildfire."""
import argparse
import json
from pathlib import Path

import frame_windows
import phases
import presentation
from compare import audit_trial, local_schedule, paired_conditions, speed_groups
from frame_clock import collection_gaps, saved_clock
from population import history, paired_population, read_population
from recording import check_steam_pair, check_timing_protocol, require


def measure(folder, seal, fire):
    trial = audit_trial(folder, "wildfire", 288, local_source=seal, sweep=True, fire=fire)
    require(not (folder / "step-times.tsv").exists(), "Extra step instrumentation")
    windows = frame_windows.read(folder, 288, fire)
    costs = None
    if (folder / "tick-phases").exists():
        costs = phases.read(folder, fire)
        require(all(w.due == costs[w.tick - 1]["due"] for w in windows), "Misaligned phase and frame ticks")
    return trial, costs, windows


def report(folder, previous=None):
    # Both archive audits check the entire save against this digest. One
    # saved clock therefore drives both the callbacks and the frame windows.
    check_timing_protocol(folder, previous, sweep=True)
    seal = (folder / "local-source").read_text()
    fire = saved_clock(folder / "copy" / (folder.name + ".timber"))
    trial, costs, windows = measure(folder, seal, fire)
    origin, work = local_schedule(folder)
    result = dict(**trial.conditions, origin=origin, savedStep=fire.saved_step, phase=fire.phase,
                  finalStep=fire.saved_step + trial.rows[-1].step,
                  collectionGaps=dict(wildfire=collection_gaps(trial.rows)),
                  speeds=speed_groups(trial.rows),
                  frameWindows=frame_windows.by_speed(windows))
    if costs is not None:
        result["phases"] = phases.summarize(costs)
    current_frames = presentation.read(folder) if (folder / "presentation").exists() else None
    if current_frames is not None:
        result["presentation"] = presentation.summarize(current_frames, costs)
    if previous is None:
        residents = read_population(folder)
        require(residents, "Missing population recording")
        result["population"] = history(residents)
        return result

    check_steam_pair(previous, folder, roles=("wildfire", "wildfire"))
    require((previous / "local-source").read_text() == seal, "Different local sources")
    earlier, prior_costs, prior_windows = measure(previous, seal, fire)
    paired_conditions(earlier, trial, 288)
    require(local_schedule(previous) == (origin, work), "Different local clock or work schedule")
    result["population"] = paired_population(previous, folder)
    require(result["population"], "Missing population recording")
    result["collectionGaps"]["previous"] = collection_gaps(earlier.rows)
    deltas = phases.differences(prior_costs, costs) if costs is not None else None
    comparison = frame_windows.build_comparison(prior_windows, windows, deltas, fire)
    if current_frames is not None:
        prior_frames = presentation.read(previous)
        result["previousPresentation"] = presentation.summarize(prior_frames, prior_costs)
        comparison["cpuFrameCrossings"] = presentation.crossings(prior_frames, current_frames, deltas)
    result["changeFromPrevious"] = comparison
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("--previous", type=Path, help="Earlier Wildfire build on the same saved colony")
    args = parser.parse_args()
    print(json.dumps(report(args.trial, args.previous), indent=2))
