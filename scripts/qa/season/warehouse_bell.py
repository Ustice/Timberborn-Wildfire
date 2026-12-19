"""Follow a paid response in the working warehouse district, including ordinary tank traffic."""
import base64
from collections import Counter
import re
from math import hypot

from bell_cost import duty_cost
from bell_water import audit_water, check_buckets
from check import Reading, require
from cooling import projection
from district import duties, water_trips
from factory import read_world
from warehouse_panel import availability, check_panel, check_reserve, check_survey

BASIN_MODES = ("paper-pond", "paper-bank", "paper-ready", "paper-room", "paper-dry")
BELL_MODES = ("paper-isolated", "paper-watch", "paper-staff", *BASIN_MODES)


def water_stock(entities):
    sizes = {"LargeTank.Folktails": 1200, "SmallTank.Folktails": 30}
    stock, capacities = {}, {}
    for entity in entities:
        if entity["Template"] not in sizes:
            continue
        key = entity["Id"].replace("-", "")
        capacities[key] = sizes[entity["Template"]]
        inv = entity["Components"].get("Inventory:Stockpile", {})
        stock[key] = sum(g["Amount"] for g in inv.get("Storage", {}).get("Goods", []) if g["Good"] == "Water")
    require(sorted(capacities.values()) == [30, 1200, 1200, 1200], "Unexpected warehouse tanks")
    return stock, capacities


def verify_setup(entities, log, mode):
    isolated = mode == "paper-isolated"
    permit = mode != "paper-watch"
    bell, = [e["Components"] for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    where = {"X": 85, "Y": 74, "Z": 5} if isolated else {"X": 97, "Y": 63, "Z": 5}
    require(bell["BlockObject"]["Coordinates"] == where and bell["Wildfire.FireBell"]["AllowTankWater"] == (mode != "paper-bank")
            and bell["WorkplacePriority"]["Priority"] == "VeryHigh", "Wrong Fire Bell setup")
    flags = [e["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"] for e in entities
             if e["Components"] is not bell and "Wildfire.FireBrigadeWorkplace" in e["Components"]]
    require(flags == [permit] * 58, "Unexpected brigade permissions")
    hauling, = [e["Components"] for e in entities if e["Template"] == "HaulingPost.Folktails"
                and e["Components"]["BlockObject"]["Coordinates"] == {"X": 83, "Y": 67, "Z": 5}]
    require(hauling["Workplace"]["DesiredWorkers"] == 4, "No job freed for keeper")
    links = re.findall(r"^BELL_LINK tick=(\d+) district=(\w+) instant=\w+ operational=(\w+)", log, re.M)
    if isolated or not re.search(r"^BELL_LINK .* hot=", log, re.M):
        # Archived recordings cannot establish the cause of a closure.
        require(links == [("0", str(not isolated), "True")], "Unexpected change in district membership")
    elif mode in ("paper-watch", "paper-staff") or "BANK_SURVEY " in log:
        check_panel(log, permit, prepared=mode == "paper-room")
    else:
        # A valid link can stay intact through a heat closure without the panel selected.
        availability(log)
    staffed = re.search(r"^DISTRICT tick=(\d+) staff=1 keeper=True ", log, re.M)
    if isolated:
        require(not staffed and "status=Link the Fire Bell entrance to a District Center with a path." in log,
                "Isolated bell did not explain the missing connection")
    else:
        require(staffed, "No keeper arrived")
        if not permit:
            require("Enable fire brigade duty at a workplace in this district." in log, "No brigade guidance")


def check_basin(opening, setup, log, mode):
    column = 95 + 128*68
    floor = column + 4*128*128
    original = opening["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    equipped = setup["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    require(original[floor] == "1", "No ground for warehouse basin")
    original[floor] = "0"
    require(equipped == original, "Unexpected change outside the basin")
    tank, = [e for e in setup["Entities"] if e["Template"] == "LargeTank.Folktails"
             and e["Components"]["BlockObject"]["Coordinates"] == {"X": 80, "Y": 59, "Z": 5}]
    destination = tank["Id"] + ":Stockpile"
    for snapshot in (opening, setup):
        reservations = (e["Components"].get("GoodReserver", {}).get("CapacityReservation", {})
                        for e in snapshot["Entities"])
        reserved = [r["GoodAmount"] for r in reservations if r.get("Inventory") == destination]
        require(reserved == [{"Good": "Water", "Amount": 1}], "Missing native capacity reservation")
    # Native filling is queued. Check the real bank after it settles, before the first duty.
    depth, banks = require_bank(log, mode)
    print("Basin at step 3", depth, "safe banks", banks)


def require_bank(log, mode):
    readings = re.findall(r"^BELL_BANK depth=(\S+) banks=(\d+)$", log, re.M)
    require(len(readings) == 1, "Missing warehouse bank survey")
    depth, banks = float(readings[0][0]), int(readings[0][1])
    expected = {"paper-pond": .9, "paper-bank": .9, "paper-dry": 0}.get(mode, .8)
    require(0 <= depth <= expected and expected - depth < .005, "Unexpected warehouse water depth")
    if expected:
        require(banks == 2, "Expected two usable banks")
    return depth, banks


def verify_full_tank(log, rows):
    # Stock alone cannot prove that the last free slot was already promised.
    room = {int(tick): (int(stock), free == "True") for tick, stock, free in re.findall(
        r"^BELL_ROOM tick=(\d+) stock=(\d+) free=(True|False)$", log, re.M)}
    starts = [int(tick) for tick, _, phase, *_ in rows if phase == "FetchingWater"]
    require(starts and room.get(0) == (1199, False), "Expected a reserved last slot before dispatch")
    require(room.get(starts[0]) == (1200, False), "First crew did not leave with a full tank")
    print("First dispatch at full capacity", starts[0])


def at_pickup(point):
    # A navigator can stop just short of the tile center. Require the
    # correct floor and a position within a tenth of either pickup.
    x, y, level = map(float, point.split(","))
    return level == 5 and any(hypot(x - bank, y - 68.5) <= .10 for bank in (94.5, 96.5))


def check_shore(log, pickups, mode):
    produced = Counter(actor for actor, source in pickups if source == "-")
    require(mode != "paper-dry" or not produced, "Shore pickup with a dry basin")
    visits = re.findall(r"^INTAKE tick=(\d+) actor=(\w+) phase=AwaitingCredit source=\S+ at=(\S+)", log, re.M)
    at_bank = Counter(actor for _, actor, point in visits if at_pickup(point))
    require(not (produced - at_bank), "Shore pickup without a matching visit to the warehouse basin")
    print("Shore pickups", sum(produced.values()), "visit steps", [int(tick) for tick, _, _ in visits])


def building_damage(world):
    """Count saved damage separately from the number of tiles ever burning."""
    damage = {}
    for line in world["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines():
        if not line.startswith("BURN\t"):
            continue
        _, encoded, amount, _ = line.split("\t")
        key = base64.b64decode(encoded, validate=True).decode()
        if key.startswith(("structure:entity:", "stockpile:entity:")) and int(amount) > 0:
            damage[key] = int(amount)
    return damage


def audit_bell(folder, log, mode, start, end, final):
    setup = Reading(folder / "equipped.timber", 128)
    require((setup.time, setup.tick, setup.phase, setup.seed) == (start.time, start.tick, start.phase, start.seed)
            and not projection(setup), "Bell setup changed the opening clock or introduced a fire")
    equipped = read_world(setup.path)
    if (folder / "bank-survey").exists():
        check_survey(log, mode)
    if mode in BASIN_MODES:
        check_basin(read_world(start.path), equipped, log, mode)
    entities = equipped["Entities"]
    verify_setup(entities, log, mode)
    before, capacities = water_stock(entities)
    closing = final["Entities"]
    damage = building_damage(final)
    print("Dawn building and stockpile damage records", len(damage), "points", sum(damage.values()))
    after, final_sizes = water_stock(closing)
    stock = {"paper-ready": 1195, "paper-room": 1159, "paper-dry": 1159}.get(mode, 1199)
    require(capacities == final_sizes and sum(before.values()) == stock, "Changed tank or opening supply")
    flow = audit_water((folder / "bell-water.txt").read_text().splitlines(), before, after,
                       allow_tank=mode != "paper-bank", capacities=capacities)
    rows = duties(log)
    pours = water_trips(rows, closing, ignition=0)
    check_buckets(flow, rows, pours)
    if "WAREHOUSE_PANEL " in log:
        check_reserve(log, closing, sum(flow.deposits.values()))
    if (folder / "delivery-panel").exists():
        from brigade_panel import check_delivery
        check_delivery(folder, log, rows)
    if mode == "paper-staff" or mode in BASIN_MODES:
        require(pours, "No paid response in the staffed district")
    else:
        require(not rows and not flow.pickups, "Unexpected response without access or permission")
    if mode == "paper-bank":
        verify_full_tank(log, rows)
    if mode in BASIN_MODES:
        check_shore(log, flow.pickups, mode)
    cost = duty_cost(rows, end.tick)
    print("Distinct volunteers", cost.volunteers, "peak fetching or delivering", cost.peak_outbound)
    print("Duties", cost.periods, "volunteer steps", cost.steps, "shore throws", len(pours) - flow.tank_throws, "tank throws", flow.tank_throws,
          "unused tank draws returned", flow.tank_returns, "total tank change", sum(after.values()) - sum(before.values()))
