"""Follow the same crew, intake and committed throws across a live district reload."""
from collections import Counter, defaultdict
from itertools import groupby
from pathlib import Path
import re
import sys

from check import CELLS, Reading, check_archive, digest, observed_steps, require
from delivery import apply_frame, coordinates
from district import duties, water_trips, workplaces, world
from incident import PINE, wind


START = PINE.hit + 10


def restored_warning(log, start, cells):
    """Require the camera target on a loaded flame before the next fire update."""
    early, marker, _ = log.partition(f"INCIDENT tick={start+1} ")
    alerts = re.findall(r"^wildfire_restored_fire_alert tick=(\d+) cell=(\d+)$", log, re.M)
    require(len(alerts) == 1 and int(alerts[0][0]) == start, "Expected one warning for the loaded fire")
    cell = int(alerts[0][1])
    require(marker and f"wildfire_timberborn_player_fire_alert_focus_ready cell_index={cell}\n" in early and
            f"wildfire_restored_fire_alert tick={start} cell={cell}\n" in early and
            cell < len(cells) and cells[cell] >> 13, "Warning did not target an opening flame in time")
    return early


def check_runner_limit(rows, *, unassigned=()):
    """Count the bell's runners at each observation, including empty trips home."""
    crew = set()
    legacy = set(unassigned)
    last = -1
    # The observer samples workers in entity order. A departure and a
    # stand-down in the same step need not appear in chronological order.
    for tick, changes in groupby(rows, lambda row: int(row[0])):
        require(tick > last, "Unordered duty observations")
        last = tick
        for _, actor, phase, loaded, owned, *_ in changes:
            if phase != "Returning":
                legacy.discard(actor)
            # A trip to deposit unused water is independent of the bell.
            if phase == "Idle" or phase == "Returning" and loaded == "True":
                crew.discard(actor)
            elif actor not in legacy:
                require(owned == "True", "Unowned brigade trip")
                crew.add(actor)
        require(len(crew) <= 3, f"More than three Fire Bell runners at step {tick-PINE.hit}")
    require(not crew, "Fire Bell runners still on duty at dawn")


def crew(file):
    entities = world(file)["Entities"]
    bell, keepers, donors = workplaces(entities)
    trips = {}
    sources = {}
    for e in entities:
        c = e["Components"]
        if e["Template"] == "Wildfire.NaturalWaterIntake":
            sources[e["Id"]] = c
        trip = c.get("Wildfire.BorrowedDutyExecutor", {})
        if not trip.get("WaterSortie"):
            continue
        recovery = c["Wildfire.BorrowedReturn"]
        goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        require(trip["Bell"] == bell["Id"] and donors[trip["Donor"]] and recovery["Assigned"] and
                not trip["Cancel"] and not trip["ReturnOnly"], "Unassigned or revoked trip")
        trips[e["Id"].replace("-", "")] = (trip, recovery, goods)
    require(all(donors.values()) and len(trips) == 3, "Expected three active volunteers")
    for trip, _, goods in trips.values():
        if trip["Phase"] in (4, 5):  # Walking to the water or waiting at its bank.
            require(not goods and trip["Intake"] in sources, "Missing intake or premature load")
        else:
            require(trip["Phase"] in (6, 7) and "Intake" not in trip and goods == [{"Good": "Water", "Amount": 1}],
                    "Loaded trip lost its water or requested another pickup")
    return trips, sources, bell["Id"], keepers, donors


def verify_receipts(folder, parent, rows, carried):
    # Allow the observer to see the same actor phase again on loading.
    # Carry the opening inventory forward only once.
    previous = [r for r in duties((parent/"game.log").read_text()) if int(r[0]) <= START]
    pours = water_trips(previous + rows, world(folder/"end.timber")["Entities"])
    require(len({step for step, _ in pours}) == len(pours), "Duplicate application step")
    require(sum(r[6] != "-" for r in rows) == len(pours), "Duplicate or unpaid receipt")
    for actor, (trip, _, goods) in carried.items():
        status = [r for r in rows if r[1] == actor]
        if not goods:
            first = next((r for r in status if r[3] == "True" or r[2] in ("Idle", "Returning")), None)
            require(first and first[3] == "True", "Original volunteer lost the pickup on reload")
            continue
        first_empty = next((r for r in status if r[3] == "False"), None)
        require(first_empty is not None, "Opening bucket still carried at dawn")
        require(first_empty[6] != "-" and coordinates(first_empty[6]) == trip["FireCell"],
                "Loaded worker failed to apply the saved bucket to the original fire")
        require(not any(r[2] in ("FetchingWater", "AwaitingCredit") for r in status[:status.index(first_empty)]),
                "Original loaded worker returned to an intake before spending water")
    return [(PINE.hit + step, coordinates(point)) for step, point in pours]


def check_trace(folder, first, end, pours, contained, *, checkpoints=()):
    saves = {s.tick: s.cells for s in checkpoints}
    targets = defaultdict(list)
    for tick, cell in pours:
        require(first.tick < tick <= end.tick, "Throw outside observed interval")
        targets[tick].append(cell)
    if contained:
        require(len(pours) == 1 and pours[0][1] == PINE.cell, "Expected one pour on the original pine")
        hit = pours[0][0]
        require(first.tick < hit < end.tick, "Missing pre- or post-delivery steps")
    cells = [0] * CELLS
    with (folder/"fire-cells.bin").open("rb") as stream:
        for tick in range(first.tick, end.tick + 1):
            for cell in targets.get(tick, ()):
                require(cells[cell] >> 13, "Throw at cold target")
            apply_frame(stream, cells, tick)
            if tick in saves:
                require(tuple(cells) == saves.pop(tick), "Observed field differs from intermediate save")
            if tick == first.tick:
                require(tuple(cells) == first.cells, "First observed field differs from save")
            for cell in targets.get(tick, ()):
                require(cells[cell] & 0xc00, "Missing water on the paid target")
            if contained:
                if tick < hit:
                    require(cells[PINE.cell] >> 13 and sum(word >= 8192 for word in cells) == 1,
                            "Fire spread before the bucket arrived")
                else:
                    require(max(cells) < 8192, "Unexpected flame after containment")
        require(not saves and not stream.read(1) and tuple(cells) == end.cells, "Terminal field differs from dawn")
    if contained:
        print("Contained at step", hit - PINE.hit, "remaining fuel", cells[PINE.cell] & 15)


def rejoin(folder, source, *, start=START):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Different restart")
    before, opening, end = (Reading(file) for file in (source, folder/"opening.timber", folder/"end.timber"))
    require(before.tick == start and end.time == 81 * 768, "Wrong restart or dawn")
    require((before.tick, before.phase, before.seed, before.cells, before.air, before.time) ==
            (opening.tick, opening.phase, opening.seed, opening.cells, opening.air, opening.time),
            "Field or clocks changed at load")
    require(wind(source) == wind(opening.path) == wind(end.path), "Wind changed")
    log, marker, _ = (folder/"game.log").read_text().partition("SEASON finished day=81")
    require(marker and "DISTRICT mode=rejoin workplaces=13 opted=13" in log and
            not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed |^wildfire_natural_ignition_", log, re.M),
            "Failed reload or repeated ignition")
    ticks = [tick for _, tick in observed_steps(folder, log)]
    require((end.tick-before.tick)*10000000 + end.phase-before.phase == (end.time-before.time)*6000000,
            "Native clock drift")
    require(ticks == list(range(start + 1, end.tick + 1)), "Skipped or repeated dispatch")
    return before, opening, end, log


def audit(folder, source):
    before, opening, end, log = rejoin(folder, source)
    original = crew(source)
    require(original == crew(opening.path), "Crew, return destination, cargo, source or consent changed")
    require(digest(folder/"probe/ComputeShaders/wildfire_compute_mac") ==
            digest(source.parent/"probe/ComputeShaders/wildfire_compute_mac"), "Changed compute shader")
    trips = original[0]
    phases = Counter(trip["Phase"] for trip, _, _ in trips.values())
    approaching = phases == {4: 1, 5: 1, 6: 1}
    require(approaching or phases == {4: 1, 5: 1, 7: 1}, "Expected fetching, waiting and carrying")
    print("Opening phases", phases)
    pours = verify_receipts(folder, source.parent, duties(log), trips)
    if approaching:
        # The slower buildup fixture has one spark and one successful throw.
        # Preserve the containment outcome even if path timing varies slightly.
        parent = source.parent
        receipts = [(int(r[0]), coordinates(r[6])) for r in duties((parent/"game.log").read_text()) if r[6] != "-"]
        require(len(receipts) == 1, "Expected one paid application in the reference")
        check_trace(parent, Reading(parent/PINE.checkpoints[0]), Reading(parent/"end.timber"), receipts, True)
    check_trace(folder, before, end, pours, approaching)
    print("Dispatches", end.tick-before.tick, "paid applications", sorted(pours))


if __name__ == "__main__":
    audit(Path(sys.argv[1]), Path(sys.argv[2]))
