"""Compare each policy against the same copied district, starting at ignition."""
from pathlib import Path
import re
import sys

from bell_resume import check_trace
from bell_stores import audit_stores, return_stores, tanks
from bell_water import WaterCheckpoint
from check import Reading, check_player, digest, require
from delivery import coordinates
from district import duties, saved_duty, volunteer_buckets, water_trips, workplaces, world
from incident import PINE, audit, checkpoints, verify_advanced, write_advanced

SOURCES = {
    "wet": "06f1e85279a2f7148128fa16506e0c91947ab70652c54a92c10e26b2e340483d",
    "dry": "c827c230d1ceeb00f8263a86d54a5c864c69da048623944e92bc80d14c1efeb4",
}


def prepare(mode, source, dest):
    basin, policy = mode.split("-")
    require((policy in ("on", "off") or mode == "wet-filters") and digest(source) == SOURCES[basin], "Unexpected crossing fixture")
    key = b'"Template":"Wildfire.FireBell.Folktails","Components":{'
    value = b'true' if policy == "on" else b'false'

    def toggle(data):
        require(data.count(key) == 1 and b'"AllowTankWater"' not in data, "Expected one legacy Fire Bell")
        return data.replace(key, key + b'"Wildfire.FireBell":{"AllowTankWater":' + value + b'},')

    write_advanced(source, dest, toggle)
    verify_advanced(source, dest, toggle)


def crossing_water(folder, before, after, *, allow_tank, handoffs=(), loaded_workers=(),
                   saves=()):
    recording = (folder / "bell-watch").read_text()
    require(recording in ("1", "stores", "checkpoints"), "Unknown crossing water recording")
    snapshots = []
    if recording == "checkpoints":
        require(saves, "Missing crossing saves")
        for name in saves:
            entities = world(folder / name)["Entities"]
            _, stock = return_stores(entities)
            carriers = volunteer_buckets(entities, allow_delivery=True)
            snapshots.append(WaterCheckpoint(name, stock, carriers))
    lines = (folder / "bell-water.txt").read_text().splitlines()
    return audit_stores(lines, before, after, include_rack=recording != "1", allow_tank=allow_tank,
                        handoffs=handoffs, loaded_workers=loaded_workers, checkpoints=snapshots)


def pending_bell_return(trip, binding, bell):
    return bool(trip.get("WaterSortie") and trip.get("Phase") in (4, 5) and trip.get("Intake") and
                trip.get("Bell") == bell and binding.get("Assigned") and
                binding.get("Destination") == bell + ":Wildfire.BucketReturns")


def closed_crew(entities):
    """Resolve the saved return plan while every tank refuses Water."""
    filters = {e["Id"] + ":Stockpile": e["Components"].get("SingleGoodAllower", {}).get("AllowedGood")
               for e in entities if e["Template"] == "SmallTank.Folktails"}
    require(len(filters) == 4 and all(value is None for value in filters.values()), "Expected four closed Water filters")
    bell, = [e["Id"] for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    crew = {}
    bell_bound = set()
    for entity in entities:
        c = entity["Components"]
        trip = saved_duty(entity)
        if not trip.get("WaterSortie"):
            continue
        worker = entity["Id"].replace("-", "")
        binding = c["Wildfire.BorrowedReturn"]
        pack = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {})
        require(trip["Phase"] in (3, 4, 5) and not pack.get("Goods"), "Expected an empty trip during filter closure")
        if "ReturningBell" in trip:
            require(trip["Phase"] == 3 and trip["ReturningBell"] == bell, "Empty walk changed bells")
        crew[worker] = (trip, binding)
        if trip["Phase"] == 3 and not binding["Assigned"]:
            continue
        destination = binding.get("Destination")
        require(binding["Assigned"], "Missing return plan")
        if destination == bell + ":Wildfire.BucketReturns":
            require(pending_bell_return(trip, binding, bell),
                    "Bell return without a matching shore trip")
            bell_bound.add(worker)
        else:
            require(destination in filters, "Unknown volunteer return destination")
    return crew, bell_bound


def check_filters(rows, working, bell_bound=frozenset()):
    # A tank-bound worker must retreat empty. A different volunteer
    # can still draw from shore with a verified Fire Bell return plan.
    checkpoint = {}
    outbound = set()
    refused = set()
    resumed = False
    for stamp, worker, phase, loaded, owned, _, _, reason, _ in rows:
        age = int(stamp) - PINE.hit
        if age < 18:
            require(loaded == "False" or (age > 10 and worker in bell_bound),
                    "Bucket filled before storage reopened without a bell return plan")
            # A quicker walk can already be turning back at the step 10 save.
            # Require the saved phase to match that worker's latest transition.
            if age <= 10:
                checkpoint[worker] = {"Returning": 3, "FetchingWater": 4, "AwaitingCredit": 5}.get(phase)
            if phase == "FetchingWater":
                require((age <= 5 or worker in bell_bound) and worker not in outbound and owned == "True",
                        "New trip with no destination")
                outbound.add(worker)
            if phase == "Returning" and reason == "return_unavailable":
                require(5 <= age and worker in outbound, "Unrelated empty return")
                refused.add(worker)
        elif phase == "FetchingWater" and worker in refused:
            resumed = True
    require(refused and set(working) == outbound and outbound - bell_bound == refused,
            "Lost a volunteer at the bank")
    require(working == checkpoint, "Step 10 saved the wrong volunteer phase")
    require(resumed, "No interrupted worker volunteered again")


def verify_filters(folder, log, rows, pours):
    require(re.findall(r"^BELL_FILTERS tick=(\d+) closed=(\w+)$", log, re.M) ==
            [("16325", "True"), ("16338", "False")], "Wrong filter schedule")
    for save, allowed in (("opening", "Water"), ("fire-16330", None), ("fire-16360", "Water")):
        entities = world(folder/(save+".timber"))["Entities"]
        require([e["Components"].get("SingleGoodAllower", {}).get("AllowedGood") for e in entities
                 if e["Template"] == "SmallTank.Folktails"] == [allowed]*4, "Wrong tank filters")
        if allowed is None:
            crew, bell_bound = closed_crew(entities)
            require(2 <= len(crew) <= 3, "Expected an interrupted brigade")
            check_filters(rows, {worker: trip["Phase"] for worker, (trip, _) in crew.items()}, bell_bound)
    require(any(age > 18 for age, _ in pours), "Missing paid throw after storage reopened")


def verify(folder, source, *, handoffs=()):
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different comparison input")
    check_player(folder)
    audit(folder)
    mode = (folder / "bell-backup").read_text()
    require(mode in {"dry-on", "wet-on", "dry-off", "wet-off", "wet-filters"}, "Unknown comparison")
    return verify_water(folder, source, mode, checkpoints(folder), handoffs=handoffs)


def verify_water(folder, source, mode, saves, *, handoffs=(), saved_shore=()):
    allow = mode.endswith("-on")
    before = world(folder / "opening.timber")["Entities"]
    end = world(folder / "end.timber")["Entities"]
    log = (folder / "game.log").read_text().partition("SEASON finished day=81")[0]
    require(len(tanks(before)) == 4 and "DISTRICT mode=rejoin workplaces=13 opted=13" in log,
            "Unexpected district setup")
    for entities in (world(source)["Entities"], before, end):
        bell, _, _ = workplaces(entities)
        require(bell["Components"]["Wildfire.FireBell"]["AllowTankWater"] is allow, "Lost water policy")
    flow = crossing_water(folder, before, end, allow_tank=allow, handoffs=handoffs,
                          loaded_workers=saved_shore, saves=saves[:-1])
    rows = duties(log)
    pours = water_trips(rows, end, flow=flow)
    if mode == "wet-filters":
        verify_filters(folder, log, rows, pours)
    # Check the wetness at the exact cell of each observed application.
    receipts = [(PINE.hit + age, coordinates(point)) for age, point in pours]
    states = [Reading(folder / name) for name in saves]
    check_trace(folder, Reading(folder / "opening.timber"), states[-1], receipts, False, checkpoints=states[:-1])
    print(mode, "tank", sum(t != "-" for _, t in flow.pickups), "shore", sum(t == "-" for _, t in flow.pickups),
          "returned", len(flow.credited), "unverified", flow.uncredited_returns)
    return flow


if __name__ == "__main__":
    if len(sys.argv) == 4:
        prepare(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
    else:
        verify(*map(Path, sys.argv[1:]))
