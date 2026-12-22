"""Compare two archived, uninterrupted Fire Bell runs across an adapter change."""
import argparse
from pathlib import Path

from check import check, rack, read_save, require, tanks
from player_receipt import check_build, digest

ADAPTER = "Scripts/Wildfire.Timberborn.dll"
STARTUP = (
    "wildfire_timberborn_world_import_entity_snapshot",
    "wildfire_timberborn_burn_damage_targets_registered",
    "wildfire_timberborn_runtime_initialize_started",
    "wildfire_timberborn_runtime_initialize_completed",
)


def startup(log):
    require("wildfire_owned_runtime_initialized" not in log, "Expected a legacy save")
    rows = [line for line in log.splitlines() if line.startswith(STARTUP)]
    require(tuple(row.split()[0] for row in rows) == STARTUP, "Missing, repeated or reordered legacy startup")
    require("status=ready" in rows[-1].split(), "Legacy startup did not finish")
    return rows


def observe(folder):
    require((folder / "bell").read_text() == "observe", "Expected uninterrupted observation")
    package = check(folder)
    require(package is not None, "Expected an archived player kit")
    adapter = package.pop(ADAPTER)
    log = (folder / "game.log").read_text()
    build, mods = check_build(folder, log)
    final = read_save(folder / "after.timber")
    entities = {e["Id"]: e for e in final["Entities"]}
    return adapter, {
        "starting save": digest(folder / "copy" / (folder.name + ".timber")),
        "Steam build": build,
        "active mods": mods,
        "player files outside the adapter": package,
        "legacy import and damage registration": startup(log),
        "volunteer transitions": [line for line in log.splitlines() if line.startswith("BELL change=")],
        "saved fire simulation": final["Singletons"]["WildfireRuntime"],
        "tank stock": tanks(entities),
        "bucket returns": rack(entities),
    }


def compare(control, candidate):
    before, expected = observe(control)
    after, actual = observe(candidate)
    require(before != after, "Both runs used the same adapter")
    for key in expected:
        require(expected[key] == actual[key], f"Different {key}")
    print(f"Legacy Fire Bell replay matched across adapters {before[:12]} and {after[:12]}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    compare(args.control, args.candidate)
