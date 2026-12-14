"""Audit the private day-80 basin and connect the native intake to each trip."""
import math
import re
from incident import PINE, require


def trial_site(mode):
    if mode in ("crossing", "crossing-empty"):
        return (35, 26, 3)
    require(mode in ("filled", "empty", "stairs", "stairs-empty", "path", "path-empty"), "Unknown pond")
    return (37, 20, 3) if mode.startswith("path") else (32, 27, 2)


def check_bridge(before, after, *, new_bell=False):
    def changes(save, other):
        ids = {e["Id"] for e in other["Entities"]}
        for entity in save["Entities"]:
            if entity["Id"] in ids:
                continue
            block = entity["Components"]["BlockObject"]
            yield (entity["Template"], *(block["Coordinates"][k] for k in "XYZ"), block.get("Orientation", "Cw0"))

    removed = list(changes(before, after))
    cleared = {("Carrot", 27, y, 3) for y in range(24, 28)}
    if new_bell:
        cleared.add(("Pine", 37, 16, 4))  # Inside the new tower footprint.
    require(len(removed) == len(cleared) and {e[:4] for e in removed} == cleared,
            "Unexpected crop or building removal")
    built = [
        ("Path", 27, 24, 3, "Cw0"), ("Path", 27, 27, 5, "Cw0"), ("Path", 32, 27, 5, "Cw0"),
        ("Platform.Folktails", 27, 26, 3, "Cw0"),
        *(("Platform.Folktails", x, 27, z, "Cw0") for x in (27, 28, 32) for z in (3, 4)),
        ("Stairs.Folktails", 27, 25, 3, "Cw180"), ("Stairs.Folktails", 27, 26, 4, "Cw180"),
        ("Stairs.Folktails", 33, 27, 4, "Cw90"), ("SuspensionBridge3x1.Folktails", 28, 27, 5, "Cw90"),
    ]
    if new_bell:
        built.append(("Wildfire.FireBell.Folktails", 38, 15, 4, "Cw270"))
    require(sorted(changes(after, before)) == sorted(built), "Unexpected bridge layout")


def excavation(folder, mode, log, world):
    x, y, z = trial_site(mode)
    require(f"DISTRICT pond={mode} x={x} y={y} z={z}\n" in log, "Wrong basin")
    before = world(folder/"opening.timber")
    after = world(folder/PINE.checkpoints[0])
    column = x + 50*y
    index = column + 2500*z
    terrain = before["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    require(terrain[index] == "1", "Expected solid ground")
    terrain[index] = "0"
    require(terrain == after["Singletons"]["TerrainMap"]["Voxels"]["Array"].split(), "Other terrain change")

    def stairs(save):
        return {e["Id"]: e["Components"]["BlockObject"] for e in save["Entities"] if e["Template"] == "Stairs.Folktails"}

    existing, current = stairs(before), stairs(after)
    added = [value for key, value in current.items() if key not in existing]
    stair = {"Coordinates": {"X": 32, "Y": 29, "Z": 3}, "Orientation": "Cw270"}
    require(existing.items() <= current.items(), "Existing stairs changed")
    if (folder/"hill-bridge").exists():
        require(mode in ("path", "crossing", "crossing-empty"), "Unexpected bridge basin")
        if (folder/"district").read_text() == "prepared":
            check_bridge(before, world(folder/"built.timber"), new_bell=True)
        else:
            check_bridge(before, after)
    else:
        require(added == ([stair] if mode.startswith("stairs") else []), "Unexpected stair change")

    def depth(save):
        entry = save["Singletons"]["WaterMapNew"]["WaterColumns"]["Array"].split()[column]
        if entry == "0":
            return 0
        amount, contamination, _, floor, _ = entry.split(":")
        require(float(contamination) == 0 and int(floor) == z, "Unexpected water column")
        return float(amount)

    require(depth(before) == 0, "Pond already wet")
    ten, forty = [world(folder/name) for name in PINE.checkpoints[1:3]]
    depths = depth(ten), depth(forty)
    require(depths[0] == 0 if mode.endswith("empty") else 0 < depths[0] <= .9, "Unexpected initial depth")
    opening_depth = depth(after)
    print("basin", mode, "depths at 0, 10 and 40", (opening_depth, *depths))
    if (folder/"district").read_text() == "prepared":
        check_bank(log, mode, opening_depth)
    if not opening_depth and depths[0] and (folder/"bell-watch").exists():
        print("Basin still dry in opening WaterMapNew. A queued fill cannot establish water availability at dispatch.")
    for save in (ten, forty):
        for entity in save["Entities"]:
            trip = entity["Components"].get("Wildfire.BorrowedDutyExecutor", {})
            if not trip.get("Intake") or not trip.get("Shore"):
                continue
            point = trip["Shore"]
            require((point["X"], point["Z"], point["Y"]) != (31.5, 27.5, 3), "Assigned inside Large Pile")


def check_bank(log, mode, depth):
    # This observer runs on the final fire step before the natural ignition.
    match = re.findall(r"^BELL_BANK depth=(\S+) banks=(\d+)$", log, re.M)
    require(len(match) == 1 and mode in ("path", "path-empty", "crossing", "crossing-empty"), "Missing pre-ignition bank survey")
    earlier, banks = match[0]
    if mode in ("path", "crossing"):
        require(.2 < float(earlier) <= .9 and .2 < depth <= .9 and 0 < int(banks) <= 4,
                "No bucket-ready pond before ignition")
    else:
        require(float(earlier) == depth == 0, "Expected a dry basin")
    print("before ignition depth", earlier, "safe banks", banks)


def intake_trips(log, rows, end, site):
    sources = {}
    for entity in end:
        if entity["Template"] == "Wildfire.NaturalWaterIntake":
            cell = entity["Components"]["BlockObject"]["Coordinates"]
            sources[entity["Id"]] = tuple(cell[k] for k in "XYZ")
    records = re.findall(r"^INTAKE tick=(\d+) actor=([0-9a-f]{32}) phase=(\w+) source=([0-9a-f-]{36}) at=(\S+)$", log, re.M)
    require(len(records) == len(re.findall("^INTAKE ", log, re.M)), "Unreadable intake")
    records.reverse()
    active = {}
    waiting = {}
    events_at_pond = []
    departures, pickups = {}, {}
    deliveries = []
    for tick, actor, phase, loaded, _, _, point, _, _ in rows:
        step = int(tick) - PINE.hit
        prior, ready_at = waiting.pop(actor, (None, None))
        if phase == "Idle":
            active.pop(actor, None)
            continue
        # Subsequent return-only jobs no longer carry an intake.
        if phase == "Returning" and point == "-" and (not records or records[-1][:3] != (tick, actor, phase)):
            continue
        require(records, "Missing intake record")
        t, who, state, source, position = records.pop()
        require((t, who, state) == (tick, actor, phase) and source in sources, "Missing intake transition")
        if phase == "FetchingWater":
            active[actor] = source
            departures[actor] = step
            pickups.pop(actor, None)
        require(active.get(actor) == source, "Changed intake mid-trip")
        px, py, pz = map(float, position.split(","))
        x, y, z = sources[source]
        # Native ticks can move a worker between the commit and its first
        # rendered receipt. Prefer the preceding ready position on this trip.
        if phase in ("AwaitingCredit", "AwaitingApplication"):
            require((phase == "AwaitingApplication") == (loaded == "True"), "Unexpected cargo while waiting")
            waiting[actor] = phase, (px, py, pz)
        at_bank = phase == "AwaitingApplication" and prior == "AwaitingCredit"
        if at_bank:
            require(math.dist(ready_at, (px, py, pz)) <= .26, "Walk between bank pickup and stationary throw")
        if (phase == "ApproachingFire" or at_bank) and loaded == "True":
            if prior == "AwaitingCredit":
                px, py, pz = ready_at
            bank = min(math.dist((px, py, pz), (x+.5+dx, y+.5+dy, z+dz))
                       for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) for dz in (0, 1))
            require(bank <= .26, "Pickup away from bank")
            pickups.setdefault(actor, step)
        if point != "-":
            if prior == "AwaitingApplication":
                px, py, pz = ready_at
            require(actor in pickups and departures[actor] <= pickups[actor] <= step,
                    "Pour without a timed pickup on this trip")
            deliveries.append((departures[actor], pickups[actor], step, sources[source]))
            tx, ty, tz = map(int, point.split(","))
            require(math.hypot(px-tx-.5, py-ty-.5) <= 2.26 and -.26 <= tz-pz <= 2.26, "Pour out of reach")
        if (x, y, z) == site:
            events_at_pond.append((step, phase, point))
    require(not records, "Extra intake transition")
    print("pond trips", events_at_pond)
    print("deliveries (departure, fill, pour, intake)", deliveries)


def check_intake_cells(entities, control, response):
    # In this paired setup no player builds on a collection point. Actual
    # water levels may differ. An invisible intake must not add solidity.
    for entity in entities:
        if entity["Template"] != "Wildfire.NaturalWaterIntake":
            continue
        cell = entity["Components"]["BlockObject"]["Coordinates"]
        index = cell["X"] + 50*cell["Y"] + 2500*cell["Z"]
        require(not ((control.cells[index] ^ response.cells[index]) & 0x1000),
                f"Intake changed terrain occupancy at {cell}")
