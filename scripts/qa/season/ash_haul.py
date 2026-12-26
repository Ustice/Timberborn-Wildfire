"""Prove the native district job takes over the unit left by an injured gatherer."""
from ash_balance import has_ash_claim, stock
from check import require


GOOD = "ContaminatedAsh"
UNIT = {"Good": GOOD, "Amount": 1}


def booking(inventory, fixed):
    return {"Inventory": inventory, "GoodAmount": UNIT, "FixedAmount": fixed, "ConsumeGood": False}


def check_hauler(rows, pile=None, *, off_duty=False):
    worker, = [key for key, row in rows.items() if has_ash_claim(row["Components"])]
    person = rows[worker]["Components"]
    # Injury clears the workplace but the destination still owns its slot.
    district = person["GoodReserver"]["CapacityReservation"]["Inventory"].split(":")[0]
    expected = None if off_duty else district
    require(person.get("Worker", {}).get("Workplace") == expected, "Unexpected employment during delivery")
    require(rows[district]["Template"] == "DistrictCenter.IronTeeth", "Expected the district worker")
    manager = person["BehaviorManager"]
    require(manager.get("ReturnToBehavior") is True and manager["RunningBehavior"] == worker + ":CarryRootBehavior" and
            manager["RunningExecutorId"] == "WalkToAccessibleExecutor", "Expected a native carry walk")
    claims = {"CapacityReservation": booking(district + ":SimpleOutputInventory", True)}
    if pile is not None:
        claims["StockReservation"] = booking(pile + ":GoodStack", False)
        require(not person.get("GoodCarrier", {}).get("CarriedGood"), "Loaded before pickup")
    else:
        require(stock(rows) == [(worker, "BeaverAdult", "GoodCarrier", GOOD, 1)] and
                person["GoodCarrier"]["CarriedGood"] == {"GoodAmount": UNIT, "Type": "Available"},
                "Expected one native load after pickup")
    require(person["GoodReserver"] == claims, "Changed pile or district reservation")
    return worker, district


def check_pickup(waiting, loaded):
    (pile, template, component, good, amount), = stock(waiting)
    require((template, component, good, amount) == ("RecoveredGoodStack", "Inventory:GoodStack", GOOD, 1),
            "Expected the original loose unit")
    require(pile not in loaded, "Recovered pile survived pickup")
    require(check_hauler(waiting, pile) == check_hauler(loaded), "Changed district job during pickup")


def elapsed(person):
    return person["BehaviorManager"]["RunningExecutorElapsedTime"]


def check_return(before, opening, final, *, off_duty=False):
    worker, district = check_hauler(before, off_duty=off_duty)
    require(check_hauler(opening, off_duty=off_duty) == (worker, district), "Lost the district job on reload")
    saved = before[worker]["Components"]
    restored = opening[worker]["Components"]
    require(saved["Character"]["Position"] == restored["Character"]["Position"] and
            elapsed(saved) == elapsed(restored), "Hauler moved or restarted the walk during reload")
    require(stock(final) == [(district, "DistrictCenter.IronTeeth", "Inventory:SimpleOutputInventory", GOOD, 1)],
            "Expected one unit at the booked district output")
    require(not has_ash_claim(final[worker]["Components"]), "Hauler retained an ash claim")
    return worker, district
