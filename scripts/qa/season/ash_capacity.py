"""Follow a full ash bin through a shift change, a single pickup and a paused inventory check."""
from pathlib import Path
import sys

from ash import check_settled_ash, clean_changes, field, same_ash
from ash_team import gatherer_balance
from check import Reading, check_archive, check_package, require
from deck import at
from ironfire import read_restart
from rebuild import read_save
from traffic import audit as audit_traffic


def check_panel(log):
    rows = [line for line in log.splitlines() if line.startswith("ASH_CAP ")]
    expected = [f"ASH_CAP stage={stage} work={stage != 2} stock=20 warn=False empty=False"
                for stage in range(1, 6)]
    require(rows == expected, "Expected five full-bin readings in shift order without a warning")


def check_shift(opening, current, worked_part, stage):
    # This fixture starts at dawn. Compare the saved schedule and day clock
    # independently of the panel's AreWorkingHours reading.
    hours = 1 if stage <= 2 else 16
    require(abs(worked_part * 24 - hours) < 0.0001, "Wrong saved shift length")
    elapsed = current.time - opening.time
    working = current.time % 768 < hours * 32
    require(current.day == opening.day and working == (stage != 2),
            "Checkpoint outside the expected shift")
    require(0 <= current.phase < 10_000_000 and current.seed == opening.seed and
            (current.tick - opening.tick) * 10_000_000 + current.phase - opening.phase == elapsed * 6_000_000,
            "Fire and native clocks diverged")


def check_full_bin(entities, flag_id, mixed):
    flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)
    require(flag["Id"] == flag_id, "Replaced the original Gatherer Flag")
    stored = check_outputs(flag, mixed)
    totals, trips = gatherer_balance(entities)
    require(not trips and totals == stored, "Expected all ash in the flag")
    # No worker can still own inbound capacity once all twenty slots are full.
    output = flag_id + ":Wildfire.FertileAshOutput"
    for entity in entities.values():
        claims = entity["Components"].get("GoodReserver", {})
        require(claims.get("CapacityReservation", {}).get("Inventory") != output,
                "Worker still holds a slot at the full flag")
    return totals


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
    return dict(goods["Inventory:Wildfire.FertileAshOutput"])


def check_ground(before, after, stage, traffic=None):
    if stage != 5:
        require(after.tick > before.tick, "Expected a later fire step")
    if stage == 1:
        check_settled_ash(before, after)
        return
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
    _, opening = read_restart(folder, source)
    _, original = read_save(source)
    flag_id = at(original, "GathererFlag.IronTeeth", 59, 65, 16)["Id"]
    log = (folder/"game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    traffic = audit_traffic(folder, complete=True) if (folder / "traffic").exists() else None
    check_panel(log)
    previous = opening
    for stage in range(1, 6):
        path = folder/f"stock-{stage}.timber"
        saved, entities = read_save(path)
        current = Reading(path, 128)
        check_ground(previous, current, stage, traffic)
        check_shift(opening, current, saved["WorkingHoursManager"]["WorkedPartOfDay"], stage)
        totals = check_full_bin(entities, flag_id, mixed=stage == 5)
        previous = current
        ground = field(current)
        require(ground == (41 if stage < 4 else 40), "Expected one replacement after freeing space")
        print(stage, "ground", ground, "fertile stock", totals["FertileAsh"])


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
