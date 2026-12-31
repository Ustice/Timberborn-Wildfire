"""Audit the day 80 Misting Tower from its last three water through the return trip."""
from check import Reading, digest, player_steps, require
from fire_clock import check_clock, check_elapsed
from mist_cloud import AREA, STREET, check_cloud
from rebuild import world
from saved_stock import stock
from traffic import require_paths

HEAT_READINGS = 19  # Opening observation and 18 consecutive fire updates.


def read_tower(path, through_road):
    _, entities = world(path)
    if through_road:
        require_paths(entities.values(), ((x, 27, 3) for x in range(19, 29)))
    return entities, mist_tower(entities)


def tower_state(path, *, through_road=False):
    _, tower = read_tower(path, through_road)
    return tank_state(tower)


def mist_tower(entities):
    tower, = (e for e in entities.values() if e["Template"] == "Wildfire.MistTower.Folktails")
    return tower


def tank_state(building):
    water = stock(building, "Wildfire.MistWater").get("Water", 0)
    tower = building["Components"]
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


def heat_window(rows, protected):
    require(len(rows) == HEAT_READINGS, "Incomplete heat exposure window")
    starts = [] if protected else [2, 8, 14]
    previous = 0
    for i, row in enumerate(rows):
        expected_water = 3 - sum(start <= i for start in starts)
        cloud = int(row["state"])
        sprayed = check_cloud(previous, cloud, row["staffed"] == "True")
        require(int(row["water"]) == expected_water and sprayed == (i in starts),
                "Unexpected spray timing or water debit")
        previous = cloud
        require(int(row["reserve"]) == (200 if protected else 40), "Wrong reserve during heat pulses")
        if protected or i <= 14:
            require(row["staffed"] == "True", "Unstaffed during the three pulses")
    peaks = [int(row["peak"]) for row in rows[1:]]
    require(all(peaks[i] >= 4 for i in (0, 6, 12)), "Missed a pulse at the tower threshold")
    return dict(spent=len(starts), heat=sum(int(r["heat"]) for r in rows[1:]),
                peak=max(peaks), hot=sum(v >= 4 for v in peaks), wet=sum(int(r["wet"]) for r in rows[1:]))


def check_pickup(rows):
    # Up to, but excluding, the first sample with the four water on board.
    reserved = False
    for i, row in enumerate(rows):
        require(row["cargo"] == "0", "Loaded before the carrying checkpoint")
        if i >= HEAT_READINGS:
            require((row["water"], row["state"], row["reserve"]) == ("0", "0", "40"),
                    "Empty tower changed before pickup")
        if row["reserved"] == "4":
            require(row["water"] == "0", "Four water would overflow the tower")
            reserved = True
        else:
            require(not reserved and row["reserved"] == "0", "Lost refill reservation before pickup")
            require(row["staffed"] == "True", "Unstaffed tower without a refill reservation")
    require(reserved, "Missing reservation before pickup")


def check_street(row, cells):
    strip = [cells[slot + height] for slot in STREET for height in (0, AREA)]
    heat = [(word >> 4) & 15 for word in strip]
    wet = sum((word >> 10) & 3 for word in strip)
    require((sum(heat), max(heat), wet) == tuple(int(row[k]) for k in ("heat", "peak", "wet")),
            "Saved street heat or wetness differs from the refill reading")


def confirm_delivery(rows, resumed):
    # While raising the reserve, the existing trip may finish but the
    # operator cannot spend the load until the player releases it.
    filled = next((i for i, r in enumerate(rows) if r["water"] == "4"), None)
    require(filled is not None and 0 < filled <= len(rows) - 8, "Missing loaded return or reserve interval")
    for row in rows[:filled]:
        require(row["state"] == "0", "Spray during the loaded return")
        require((row["cargo"], row["reserved"], row["water"]) == ("4", "4", "0"), "Water lost in transit")
    for row in rows[filled:]:
        require(row["cargo"] == row["reserved"] == "0", "Duplicate delivery")
    require(all(r["water"] == "4" and r["state"] == "0" for r in rows[filled:-1]), "Premature spray")
    # The observer records before moving the slider. The carrying save
    # includes the new reserve, while the departure sample still shows 40.
    for i, row in enumerate(rows):
        raised = (resumed or i > 0) and i <= filled + 5
        require(row["reserve"] == ("200" if raised else "40"), "Missing reserve transition")
    require(int(rows[filled + 1]["peak"]) >= 4 and int(rows[-2]["peak"]) >= 4, "Missing heat challenge")
    require(rows[-1]["water"] == "3" and check_cloud(0, int(rows[-1]["state"]), rows[-1]["staffed"] == "True"),
            "Wrong first spray")
    return filled


def refill_operator(entities, tower, *, loaded):
    worker, = (e for e in entities.values() if e["Components"].get("Worker", {}).get("Workplace") == tower["Id"])
    target = tower["Id"] + ":Wildfire.MistWater"
    reservations = [e["Id"] for e in entities.values() if
                    e["Components"].get("GoodReserver", {}).get("CapacityReservation", {}).get("Inventory") == target]
    require(reservations == ([worker["Id"]] if loaded else []), "Unexpected tower capacity reservations")
    c = worker["Components"]
    claims = c.get("GoodReserver", {})
    require("StockReservation" not in claims, "Operator still has a stock reservation")
    if loaded:
        capacity = claims["CapacityReservation"]
        goods = c["GoodCarrier"]["CarriedGood"]["GoodAmount"]
        require(goods == {"Good": "Water", "Amount": 4} == capacity["GoodAmount"],
                "Wrong cargo or destination amount")
        require(capacity["FixedAmount"] is True and capacity["ConsumeGood"] is False,
                "Expected fixed delivery to the tower")
    else:
        require("GoodCarrier" not in c and "CapacityReservation" not in claims, "Operator still owns a delivery")
    return worker


def refill_worker(path, loaded):
    # The shift and hillside trials check assignment separately from attendance.
    _, entities = world(path)
    tower = mist_tower(entities)
    return tower["Id"], refill_operator(entities, tower, loaded=loaded)["Id"]


def read_checkpoint(path, *, loaded=False, through_road=False):
    entities, tower = read_tower(path, through_road)
    worker = refill_operator(entities, tower, loaded=loaded)
    building = worker["Components"].get("Enterer", {}).get("CurrentBuilding")
    require(building == (None if loaded else tower["Id"]), f"Wrong operator location in {path.name}")
    return (tower["Id"], worker["Id"]), tank_state(tower)


def refill_checkpoint(path, expected, *, loaded=False):
    crew, state = read_checkpoint(path, loaded=loaded)
    require(state == expected, f"Wrong tank, droplets or reserve in {path.name}")
    return crew


def return_trip(rows, smoke):
    require([int(r["return"]) for r in rows] == list(range(41)), "Missing return samples")
    require([int(r["tick"]) for r in rows] == list(range(41)), "Skipped field during return")
    filled = next((i for i, r in enumerate(rows) if r["water"] == "4"), None)
    require(filled is not None and filled > 0 and rows[-1]["staffed"] == "True", "Operator did not finish the trip")
    for i, r in enumerate(rows):
        require(r["safe"] in ("True", "False"), "Missing operator safety reading")
        state = int(r["cargo"]), int(r["held"]), int(r["water"])
        require(state == ((4, 4, 0) if i < filled else (0, 0, 4)), "Return cargo or reservation mismatch")
    plume = [int(r["smoke"]) for r in rows]
    require(all(value >= 0 for value in plume), "Invalid smoke reading")
    if smoke:
        require(plume[0] == 0 and any(plume[1:filled]), "Missing plume before delivery")
    else:
        require(not any(plume), "Unexpected smoke in control")
    result = dict(delivered=filled, unsafe=sum(r["safe"] == "False" for r in rows[:filled]), peak=max(plume))
    if not any("tainted" in row or "sources" in row for row in rows):
        return result  # Original crossing recordings measured only total smoke.

    require(all("tainted" in row and "sources" in row for row in rows), "Incomplete crossing readings")
    # One of the six head-height cells is solid in this saved street.
    expected = [5 if smoke and i < 10 else 0 for i in range(len(rows))]
    require([int(row["sources"]) for row in rows] == expected, "Wrong smoke inputs over the crossing")
    tainted = [int(row["tainted"]) for row in rows]
    require(all(0 <= amount <= total for amount, total in zip(tainted, plume)), "Invalid contaminated smoke reading")
    if smoke:
        require(any(tainted[1:filled]), "No contaminated smoke over the crossing before delivery")
    return dict(result, taintedPeak=max(tainted))


def audit_return(trial, source, mode, log):
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    end = trial / "final.timber"
    worker = refill_checkpoint(source, (0, 0, 200), loaded=True)
    require(refill_checkpoint(end, (4, 0, 200)) == worker, "Different operator or tower")
    start, finish = Reading(source), Reading(end)
    require(finish.tick == start.tick + 40, "Wrong final fire step")
    check_elapsed(start, finish, player_steps(trial))
    rows = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
            if line.startswith("MIST return=")]
    return return_trip(rows, mode == "return-smoke")


def check_refill_steps(rows, opening, checkpoints, events):
    # Row zero is the opening field. Delivery and spray are saved on their own observations.
    require(len(events) == len(rows) - 1, "Missing or repeated fire step")
    for index, saved in checkpoints:
        require(saved.tick == opening.tick + index, f"Wrong fire tick at refill sample {index}")
        if index == 0:
            require(saved.time == opening.time, "Operator advanced while the loaded game was paused")
        check_street(rows[index], saved.cells)
    check_clock(opening, [saved for _, saved in checkpoints], events)


def audit_refill(trial, source, mode, log):
    rows = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
            if line.startswith("MIST refill=")]
    require(rows and [int(row["refill"]) for row in rows] == list(range(1, len(rows) + 1)), "Missing refill samples")
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    opening = Reading(source)
    events = player_steps(trial)
    if mode == "carry":
        worker = refill_checkpoint(source, (0, 0, 200), loaded=True)
        result = {}
        loaded = trial / "restored.timber"
    else:
        worker = refill_checkpoint(source, (3, 0, 40))
        result = heat_window(rows[:HEAT_READINGS], mode == "hold")
        if mode == "hold":
            held = trial / "held.timber"
            require(len(rows) == HEAT_READINGS, "Unexpected length of protected heat trial")
            require(refill_checkpoint(held, (3, 0, 200)) == worker, "Tower or operator changed during hold")
            require(all(row["reserved"] == row["cargo"] == "0" for row in rows), "Refill during protected hold")
            check_refill_steps(rows, opening, [(len(rows) - 1, Reading(held))], events)
            return result
        loaded = trial / "carrying.timber"
    require(refill_checkpoint(loaded, (0, 0, 200), loaded=True) == worker, "Wrong refill trip")
    saved = Reading(loaded)
    start = saved.tick - opening.tick
    require(0 <= start < len(rows) and (start == 0) == (mode == "carry"), "Wrong carrying checkpoint tick")
    checkpoints = [(start, saved)]
    if mode == "refill":
        check_pickup(rows[:start])
    filled = confirm_delivery(rows[start:], mode == "carry")
    for name, index in (("full", start + filled), ("spray", len(rows) - 1)):
        path = trial / (name + ".timber")
        checkpoints.append((index, Reading(path)))
        expected = tuple(int(rows[index][k]) for k in ("water", "state", "reserve"))
        require(refill_checkpoint(path, expected) == worker, "Tower or operator changed during refill")
    check_refill_steps(rows, opening, checkpoints, events)
    return dict(result, returnSteps=filled)
