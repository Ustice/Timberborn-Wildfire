"""Follow a full ash bin through a shift change, a single pickup and a paused inventory check."""
from pathlib import Path
import sys

from ash import clean_changes, field, same_ash
from ash_team import gatherer_balance
from check import Reading, check_archive, check_package, digest, require
from deck import at, world
from traffic import audit as audit_traffic


def check_outputs(flag, mixed):
    # A flag has separate inventories for ash and plants. Flattening them
    # would accept contaminated ash in the berry bin.
    goods = {}
    for name, inventory in flag["Components"].items():
        if not name.startswith("Inventory:"):
            continue
        batch = inventory.get("Storage", {}).get("Goods", [])
        if batch:
            goods[name] = sorted((item["Good"], item["Amount"]) for item in batch)

    expected = {"Inventory:Wildfire.FertileAshOutput": [("FertileAsh", 20)]}
    if mixed:
        expected["Inventory:Wildfire.FertileAshOutput"] = [("ContaminatedAsh", 2), ("FertileAsh", 18)]
        expected["Inventory:SimpleOutputInventory"] = [("Berries", 3)]
    require(goods == expected, "Wrong goods in the flag's ash or plant output")


def check_ground(before, after, stage, traffic=None):
    if stage == 4:
        # Only one clean deposit can supply the slot opened at stage 3.
        changes = clean_changes(before, after)
        require(len(changes) == 1, "Expected one depleted deposit")
        (cell, amounts), = changes.items()
        require(amounts in {(1, 0), (2, 1), (3, 2)}, "Expected one clean ash pickup")
        if traffic is not None:
            check_pickup(traffic, before.tick, after.tick, cell)
        return
    require(same_ash(before, after), "Ash moved or changed grade while the flag was full")
    if stage == 5:
        require(after.tick == before.tick, "Simulation advanced during the paused inventory check")


def check_pickup(lines, opened, refilled, cell):
    # Use the deposit that lost ash, even when another pile is directly above it.
    row, x = divmod(cell, 128)
    z, y = divmod(row, 128)
    target = f"{x},{y},{z}"
    workers = set()
    visited = False
    for line in lines:
        tick, worker, tile, *_, action = line.split("\t")
        if action != "AshHarvestExecutor":
            continue
        require(opened < int(tick) <= refilled, "Ash trip while the flag was full")
        workers.add(worker)
        visited = visited or tile == target
    require(len(workers) == 1, "Expected one gatherer for the freed slot")
    require(visited, "Gatherer never visited the depleted ash tile")


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong source")
    log = (folder/"game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    traffic = audit_traffic(folder, complete=True) if (folder / "traffic").exists() else None
    previous = None
    for stage in range(1, 6):
        path = folder/f"stock-{stage}.timber"
        _, entities = world(path)
        totals, trips = gatherer_balance(entities)
        units = totals["FertileAsh"]
        require(totals["ContaminatedAsh"] == (2 if stage == 5 else 0), "Unexpected contaminated ash total")
        current = Reading(path, 128)
        if previous is not None:
            check_ground(previous, current, stage, traffic)
        previous = current
        ground = field(current)
        expected = 18 if stage == 5 else 20
        require(f"ASH_CAP stage={stage} work={stage != 2} stock=20 warn=False empty=False" in log,
                f"Wrong shift, idle warning or empty inventory at checkpoint {stage}")
        check_outputs(at(entities, "GathererFlag.IronTeeth", 59, 65, 16), mixed=stage == 5)
        require(not trips and units == expected, "Expected all fertile ash in the flag")
        require(ground == (41 if stage < 4 else 40), "Expected one replacement after freeing space")
        print(stage, "ground", ground, "fertile stock", units)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
