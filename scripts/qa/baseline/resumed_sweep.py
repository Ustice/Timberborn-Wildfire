"""Measure one packaged replay of a colony already running Wildfire."""
import argparse
import json
from pathlib import Path

import frame_windows
import phases
import presentation
from compare import audit_trial, local_schedule, speed_groups
from frame_clock import saved_clock
from population import history, read_population
from recording import require


def report(folder):
    seal = (folder / "local-source").read_text()
    fire = saved_clock(folder / "copy" / (folder.name + ".timber"))
    trial = audit_trial(folder, "wildfire", 288, local_source=seal, sweep=True, fire=fire)
    origin, _ = local_schedule(folder)
    residents = read_population(folder)
    require(residents, "Missing population recording")
    require((folder / "presentation").exists() == (folder / "presentation.tsv").exists(),
            "Incomplete presentation recording")
    costs = phases.read(folder, fire)
    windows = frame_windows.read(folder, 288, fire)
    require(all(w.due == costs[w.tick - 1]["due"] for w in windows), "Misaligned phase and frame ticks")
    result = dict(**trial.conditions, origin=origin, savedStep=fire.saved_step, phase=fire.phase,
                  finalStep=fire.saved_step + trial.rows[-1].step,
                  population=history(residents),
                  speeds=speed_groups(trial.rows), phases=phases.summarize(costs),
                  frameWindows=frame_windows.by_speed(windows))
    if (folder / "presentation").exists():
        result["presentation"] = presentation.summarize(folder, costs)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    print(json.dumps(report(parser.parse_args().trial), indent=2))
