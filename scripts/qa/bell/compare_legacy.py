"""Compare two archived, uninterrupted Fire Bell runs across an adapter change."""
import argparse
from pathlib import Path

from check import check, rack, read_save, require, tanks
from player_receipt import adapter_run, compare_adapters

REGISTRATION = "wildfire_timberborn_burn_damage_targets_registered"
STARTUP = (
    "wildfire_timberborn_world_import_entity_snapshot",
    REGISTRATION,
    "wildfire_timberborn_runtime_initialize_started",
    "wildfire_timberborn_runtime_initialize_completed",
)


def target_count(line):
    return next((part.removeprefix("targets=") for part in line.split() if part.startswith("targets=")), "unknown")


def startup(log):
    require("wildfire_owned_runtime_initialized" not in log, "Expected a legacy save")
    rows = [line for line in log.splitlines() if line.startswith(STARTUP)]
    opening = rows[:len(STARTUP)]
    require(tuple(row.split()[0] for row in opening) == STARTUP, "Missing, repeated or reordered legacy startup")
    require("status=ready" in opening[-1].split(), "Legacy startup did not finish")

    # A sapling can refresh the registry after the game is ready. Keep the
    # fixed-roster check, but distinguish this from registering twice at load.
    if len(rows) > len(STARTUP):
        event = rows[len(STARTUP)]
        require(event.split()[0] == REGISTRATION, "Repeated legacy startup")
        raise ValueError(f"Damage registration repeated after startup "
                         f"({target_count(opening[1])} to {target_count(event)} targets)")
    return opening


def observe(folder):
    require((folder / "bell").read_text() == "observe", "Expected uninterrupted observation")
    package = check(folder)
    require(package is not None, "Expected an archived player kit")
    log = (folder / "game.log").read_text()
    final = read_save(folder / "after.timber")
    entities = {e["Id"]: e for e in final["Entities"]}
    return adapter_run(folder, log, package, {
        "legacy import and damage registration": startup(log),
        "volunteer transitions": [line for line in log.splitlines() if line.startswith("BELL change=")],
        "saved fire simulation": final["Singletons"]["WildfireRuntime"],
        "tank stock": tanks(entities),
        "bucket returns": rack(entities),
    })


def compare(control, candidate):
    before, after = compare_adapters(observe(control), observe(candidate))
    print(f"Legacy Fire Bell replay matched across adapters {before} and {after}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    compare(args.control, args.candidate)
