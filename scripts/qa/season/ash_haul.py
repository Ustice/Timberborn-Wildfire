"""Prove the native district job takes over the unit left by an injured gatherer."""
from ash_balance import has_ash_claim, stock
from check import require


GOOD = "ContaminatedAsh"
UNIT = {"Good": GOOD, "Amount": 1}


def booking(inventory, fixed):
    return {"Inventory": inventory, "GoodAmount": UNIT, "FixedAmount": fixed, "ConsumeGood": False}


def check_hauler(rows, pile=None):
    worker, = [key for key, row in rows.items() if has_ash_claim(row["Components"])]
    person = rows[worker]["Components"]
    district = person["Worker"]["Workplace"]
    require(rows[district]["Template"] == "DistrictCenter.IronTeeth", "Expected the district worker")
    manager = person["BehaviorManager"]
    require(manager["RunningBehavior"] == worker + ":CarryRootBehavior" and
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


def check_return(before, opening, final):
    worker, district = check_hauler(before)
    require(check_hauler(opening) == (worker, district), "Lost the district job on reload")
    require(before[worker]["Components"]["Character"]["Position"] ==
            opening[worker]["Components"]["Character"]["Position"], "Hauler moved during reload")
    require(stock(final) == [(district, "DistrictCenter.IronTeeth", "Inventory:SimpleOutputInventory", GOOD, 1)],
            "Expected one unit at the booked district output")
    require(not has_ash_claim(final[worker]["Components"]), "Hauler retained an ash claim")
