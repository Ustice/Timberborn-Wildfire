"""Compare the owned first import and the first badtide day across an adapter change."""
import argparse
import json
import zipfile
from pathlib import Path

from check import check_player, require
from midgame import audit, block_site, report_fields
from owned_grid import checkpoint
from player_receipt import adapter_run, compare_adapters


def startup(log):
    markers = ("wildfire_timberborn_world_import_entity_snapshot", "wildfire_owned_runtime_initialized",
               "wildfire_timberborn_runtime_initialize_completed")
    rows = [line for line in log.splitlines() if line.startswith(markers)]
    require(tuple(row.split()[0] for row in rows) == markers, "Expected one owned import")
    require("origin=new_world tick=0 " in rows[1] and "status=ready" in rows[2].split(), "Incomplete first import")
    return rows


def observe(folder, *, candidate):
    states, roll, pace = audit(folder)
    require(pace == 1, "Expected ordinary fire timing")
    package = check_player(folder)
    log = (folder / "game.log").read_text()
    if candidate:
        require("wildfire_timberborn_burn_damage_targets_registered " not in log,
                "Owned startup built a legacy damage registry")
    with zipfile.ZipFile(states[0].path) as archive:
        opening = json.loads(archive.read("world.json"))["Singletons"]["WildfireRuntime"]
    return states, adapter_run(folder, log, package, {
        "owned initialization": startup(log),
        "opening Wildfire state": opening,
        "ignition opportunity": roll,
    })


def check_pine(index, source, planted, stump):
    # This fixture can finish one harvest on opposite sides of the final save.
    # A difference in the packed fuel alone does not establish that it did.
    site = index % 128, index // 128 % 128, index // 16384
    _, initial, opening = source
    _, grid, world = planted
    _, bare, remnants = stump
    original = initial.entities.get(initial.targets[index])
    replacement = grid.entities.get(grid.targets[index])
    tree = world.get(replacement, {})
    old = remnants.get(original, {})
    require(original in opening and original not in world and replacement not in opening
            and replacement not in remnants and bare.targets[index] == 0,
            "Expected the original stump and a newly bound pine")
    require(not opening[original]["Components"].get("LivingNaturalResource", {}).get("IsDead"),
            "Expected a living pine at the start")
    for entity in (opening[original], tree, old):
        require(entity.get("Template") == "Pine" and block_site(entity) == site, "Different pine site")
    parts = tree["Components"]
    require(not parts.get("LivingNaturalResource", {}).get("IsDead") and
            0 <= parts.get("Growable", {}).get("GrowthProgress", 1) < 1 / 3, "Not a live sapling")
    cut = old["Components"]
    require(cut.get("LivingNaturalResource", {}).get("IsDead") and
            cut.get("Yielder:Cuttable", {}).get("Yield") == {"Good": "Log", "Amount": 0},
            "Missing native cut remnant")
    return site


def compare_fields(before, after):
    for a, b in zip(before, after, strict=True):
        require(a.air == b.air, f"Different transport on day {a.day}")
        if a.cells == b.cells:
            continue
        changes = [i for i, (x, y) in enumerate(zip(a.cells, b.cells, strict=True)) if x != y]
        require(a.day == 454 and len(changes) == 1, f"Unexpected field changes on day {a.day}")
        i, = changes
        planted, stump = sorted((a, b), key=lambda state: state.cells[i] & 15, reverse=True)
        # Only the pine material and its eight fuel units can differ.
        require((stump.cells[i] & ~0x0c00) == 0 and planted.cells[i] == (stump.cells[i] | 0x1308),
                "Unexplained change in fire field")
        site = check_pine(i, checkpoint(before[0].path), checkpoint(planted.path), checkpoint(stump.path))
        print("Native difference at", site, "with a new pine and an empty stump")


def compare(control, candidate):
    before, left = observe(control, candidate=False)
    after, right = observe(candidate, candidate=True)
    original, revised = compare_adapters(left, right)
    try:
        compare_fields(before, after)
    except ValueError:
        for a, b in zip(before, after, strict=True):
            if a.cells != b.cells or a.air != b.air:
                report_fields(a, b)
        raise
    print("Owned first import matched", original, revised)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    compare(args.control, args.candidate)
