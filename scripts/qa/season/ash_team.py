"""Follow two autonomous gatherers, counting goods in native hands and stores."""
from collections import Counter
from pathlib import Path
import re
import sys

from ash import check_settling, field
from check import Reading, check_archive, check_package, digest, player_steps, require
from deck import at, world


def accounts(entities):
    units = 0
    trips = {}
    for key, entity in entities.items():
        c = entity["Components"]
        good = c.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        carrying = good.get("Amount", 0) if good.get("Good") == "FertileAsh" else 0
        units += carrying
        for name, inv in c.items():
            if name.startswith("Inventory:"):
                units += sum(g["Amount"] for g in inv.get("Storage", {}).get("Goods", []) if g["Good"] == "FertileAsh")
        job = c.get("Wildfire.AshHarvestExecutor")
        if job:
            seat = c["GoodReserver"]["CapacityReservation"]
            require(seat["Inventory"] == job["Workplace"] + ":Wildfire.FertileAshOutput" and
                    seat["GoodAmount"] == {"Good": "FertileAsh", "Amount": 1}, "Lost a gatherer reservation")
            require(carrying == int(job["Phase"] >= 4), "Cargo before receipt or missing unit")
            trips[key] = job, seat, good
    return units, trips


def audit(folder, source):
    check_archive(folder)
    files = check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong copy")
    log = (folder/"game.log").read_text()
    require("ASH_TEAM finished" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    require(not re.search(r"^ASH_ACTIVE .*warning=True", log, re.M), "No-work warning on an active ash trip")
    before, original = world(source)
    opened, workers = world(folder/"opening.timber")
    require(before == opened and accounts(original) == accounts(workers), "Changed field, job or inventory at load")
    total = field(Reading(source, 128)) + accounts(original)[0]
    mode = (folder/"collect-ash").read_text()
    if mode == "pair":
        check_settling(folder, Reading(source, 128))
    else:
        require(files == check_package(source.parent, "SeasonObserver"), "Different build on reload")
    if mode in ("pair-outbound", "pair-pending"):
        expected_phase = 1 if mode == "pair-outbound" else 3
        units, returning = accounts(workers)
        require(units == 0 and 1 <= len(returning) <= 2, "Wrong unpaid roster at restart")
        require(any(job["Phase"] == expected_phase for job, _, _ in returning.values()), "Wrong restart phase")
        for owner, (job, _, _) in returning.items():
            require(log.count(f"worker={owner} phase=Returning cell={job['Cell']}\n") == 1,
                    "Expected one receipt per restored worker and deposit")
    if mode == "pair":
        require(all((folder / (name+".timber")).exists() for name in ("outbound", "pending", "carrying")),
                "Missing pickup checkpoint")
    for name in ("outbound", "pending", "carrying", "observed"):
        path = folder/(name+".timber")
        if not path.exists():
            continue
        _, entities = world(path)
        units, trips = accounts(entities)
        reading = Reading(path, 128)
        ground = field(reading)
        incoming = Counter(job["Cell"] for job, _, _ in trips.values() if job["Phase"] < 4)
        require(all(count <= (reading.air[cell] >> 9 & 7) for cell, count in incoming.items()),
                "More gatherers than available units")
        if name in ("outbound", "pending", "carrying"):
            paid = sum(job["Phase"] >= 4 for job, _, _ in trips.values())
            require(1 <= len(trips) <= 2 and paid == units and bool(paid) == (name == "carrying"),
                    "Wrong first pickup or cargo")
        if name == "outbound":
            require(any(job["Phase"] == 1 for job, _, _ in trips.values()), "Expected an approaching worker")
        if name == "pending":
            require(any(job["Phase"] == 3 for job, _, _ in trips.values()), "Expected pending collection")
        print(name, "ground", ground, "goods", units, "trips", [(t["Phase"], t["Cell"]) for t, _, _ in trips.values()])
        require(ground + units == total, "Missing or extra ash")
        if name == "observed":
            require(units > 0, "No completed harvest")
            for x in (59, 61):
                flag = at(entities, "GathererFlag.IronTeeth", x, 65, 16)
                require(flag["Components"]["GatherablePrioritizer"]["PrioritizedGatherable"] == "FertileAshField",
                        "Wrong gathering priority")
    require((folder/"observed.timber").exists(), "Missing follow-up save")


def timeline(folder):
    start, end = (Reading(folder / f"{name}.timber", 128).tick for name in ("opening", "observed"))
    ticks = [tick for _, tick in player_steps(folder)]
    require(ticks[:end - start] == list(range(start + 1, end + 1)), "Missing fire steps in gatherer replay")
    changes = []
    for line in (folder / "game.log").read_text().splitlines():
        if not line.startswith("ASH_TEAM step="):
            continue
        match = re.fullmatch(r"ASH_TEAM step=(\d+) worker=(\S+) phase=(\w+) cell=(\d+)", line)
        require(match, "Malformed gatherer observation")
        step, worker, phase, cell = match.groups()
        tick = start + int(step)
        require(tick <= end, "Gatherer observation outside the saved interval")
        changes.append((tick, worker, phase, int(cell)))
    return start, end, changes


def compare_trips(original, restart, saved_jobs):
    begin, end, before = original
    loaded, finish, after = restart
    require(begin < loaded < end < finish, "Expected an overlapping restart")

    # The first sample after load repeats the saved state. At the other
    # boundary Checkpoint finishes the tick after the observer sampled it.
    # Compare ordered changes per worker between these two boundaries.
    def interior(rows):
        return sorted((row for row in rows if loaded < row[0] < end), key=lambda row: row[1])

    expected = interior(before)
    require(any(row[2] == "Returning" for row in expected), "No paid pickup in the shared interval")
    require(expected == interior(after), "Different gatherer trips between checkpoints")

    # Use the actual final save for the last tick, including any worker
    # who arrived after the last observation but before serialization.
    active = {worker: (phase, cell) for tick, worker, phase, cell in after if tick <= end}
    require({k: v for k, v in active.items() if v[0] != "Idle"} == saved_jobs, "Different final gatherer jobs")
    return len(expected), end - loaded - 1


def compare(pair, restart, source):
    mode = (restart / "collect-ash").read_text()
    require((pair / "collect-ash").read_text() == "pair" and mode in ("pair-outbound", "pair-pending"),
            "Expected a two-flag run and its restart")
    audit(pair, source)
    audit(restart, pair / (mode.removeprefix("pair-") + ".timber"))
    _, trips = accounts(world(pair / "observed.timber")[1])
    phases = ("Idle", "Approaching", "Harvesting", "ReadyToCollect", "Returning", "HoldingForDeposit")
    jobs = {worker: (phases[job["Phase"]], job["Cell"]) for worker, (job, _, _) in trips.items()}
    changes, steps = compare_trips(timeline(pair), timeline(restart), jobs)
    print(f"Matched {changes} gatherer transitions over {steps} interior steps. Active jobs at the boundary: {len(jobs)}")


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
