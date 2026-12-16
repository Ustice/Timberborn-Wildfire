"""Follow a paid response in the working warehouse district, including ordinary tank traffic."""
import base64
import re

from bell_cost import duty_cost
from bell_water import audit_water, check_buckets
from check import Reading, require
from cooling import projection
from district import duties, water_trips
from factory import read_world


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
    require(bell["BlockObject"]["Coordinates"] == where and bell["Wildfire.FireBell"]["AllowTankWater"]
            and bell["WorkplacePriority"]["Priority"] == "VeryHigh", "Wrong Fire Bell setup")
    flags = [e["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"] for e in entities
             if e["Components"] is not bell and "Wildfire.FireBrigadeWorkplace" in e["Components"]]
    require(flags == [permit] * 58, "Unexpected brigade permissions")
    hauling, = [e["Components"] for e in entities if e["Template"] == "HaulingPost.Folktails"
                and e["Components"]["BlockObject"]["Coordinates"] == {"X": 83, "Y": 67, "Z": 5}]
    require(hauling["Workplace"]["DesiredWorkers"] == 4, "No job freed for keeper")
    links = re.findall(r"^BELL_LINK tick=(\d+) district=(\w+) instant=\w+ operational=(\w+)", log, re.M)
    require(links == [("0", str(not isolated), "True")], "Unexpected change in district membership")
    staffed = re.search(r"^DISTRICT tick=(\d+) staff=1 keeper=True ", log, re.M)
    if isolated:
        require(not staffed and "status=Link the Fire Bell entrance to a District Center with a path." in log,
                "Isolated bell did not explain the missing connection")
    else:
        require(staffed, "No keeper arrived")
        if not permit:
            require("Enable fire brigade duty at a workplace in this district." in log, "No brigade guidance")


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
    entities = read_world(setup.path)["Entities"]
    verify_setup(entities, log, mode)
    before, capacities = water_stock(entities)
    closing = final["Entities"]
    damage = building_damage(final)
    print("Dawn building and stockpile damage records", len(damage), "points", sum(damage.values()))
    after, final_sizes = water_stock(closing)
    require(capacities == final_sizes and sum(before.values()) == 1199, "Changed tank or opening supply")
    flow = audit_water((folder / "bell-water.txt").read_text().splitlines(), before, after,
                       allow_tank=True, capacities=capacities)
    rows = duties(log)
    pours = water_trips(rows, closing, ignition=0)
    check_buckets(flow, rows, pours)
    if mode == "paper-staff":
        require(pours and flow.tank_throws, "No paid response in the staffed district")
    else:
        require(not rows and not flow.pickups, "Unexpected response without access or permission")
    periods, steps = duty_cost(rows, end.tick)
    print("Duties", periods, "volunteer steps", steps, "tank throws", flow.tank_throws,
          "tank returns", flow.tank_returns, "total tank change", sum(after.values()) - sum(before.values()))
