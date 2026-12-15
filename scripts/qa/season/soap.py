"""Distinguish the paused need check from autonomous visits to the same shower."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, require
from deck import at, world


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    mode = (folder/"soap").read_text()
    if mode in ("workshop", "resume", "transit", "field", "gathered"):
        if mode == "gathered":
            require(soap_stock(world(source)[1]) == soap_stock(world(folder/"opening.timber")[1]),
                    "Restart changed physical goods")
        audit_supply(folder, mode, log)
        return
    if mode == "visit":
        audit_visits(folder, log)
        return
    require(re.findall(r"^SOAP (.+)$", log, re.M) == [
        "WildfireSunflowerOil inputs=SunflowerSeeds",
        "WildfireSoap inputs=WildfireSunflowerOil,WildfireAsh",
        "residents=21 clean=1 wet=unchanged"], "Incomplete recipe or resident check")
    before, residents = world(folder/"opening.timber")
    after, washed = world(folder/"washed.timber")
    require(before == after and residents.keys() == washed.keys(), "Changed simulation or population")
    changed, = [k for k in residents if washed[k] != residents[k]]
    require(washed[changed]["Template"] in ("BeaverAdult", "BeaverChild"), "Unexpected wash target")
    needs = washed[changed]["Components"]["NeedManager"]["Needs"]
    needs.remove({"Name": "WildfireCleanFur", "Points": 1.0})
    require(washed == residents, "Another need, inventory or entity changed")
    print("Two optional recipes registered. One mock wash added Clean Fur only. No goods consumed.")


def fur(entities, need):
    return {key: n["Points"] for key, e in entities.items()
            for n in e["Components"].get("NeedManager", {}).get("Needs", [])
            if n["Name"] == need and n["Points"] > 0}


def dish(entities):
    shower, = [e for e in entities.values() if e["Template"] == "Shower.Folktails"]
    stock = shower["Components"].get("Inventory:Wildfire.SoapDish", {}).get("Storage", {}).get("Goods", [])
    return shower["Id"], stock


SOAP_GOODS = {"WildfireSunflowerOil", "WildfireAsh", "ContaminatedAsh", "WildfireSoap"}


def soap_stock(entities):
    """Ignore district statistics and reservations. Count only physical goods."""
    stock = []
    for key, e in entities.items():
        components = e["Components"]
        for name, part in components.items():
            if name.startswith("Inventory:"):
                for good in part.get("Storage", {}).get("Goods", []):
                    if good["Good"] in SOAP_GOODS:
                        stock.append((key, name, good["Good"], good["Amount"]))
        held = components.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if held.get("Good") in SOAP_GOODS:
            stock.append((key, "GoodCarrier", held["Good"], held["Amount"]))
    return sorted(stock)


def active_visit(entities, shower, paid):
    visit = entities[shower]["Components"]["Wildfire.ShowerVisit"]
    resident = visit["Resident"]
    behavior = entities[resident]["Components"]["BehaviorManager"]["RunningBehavior"]
    require(behavior == shower + ":AttractionNeedBehavior" and visit["Decided"] and visit["Paid"] == paid,
            "Visit and native behavior disagree")
    require(fur(entities, "WetFur")[resident] > visit["InitialWet"], "Visitor not getting wet")
    require(fur(entities, "WildfireCleanFur") == ({resident: 1.0} if paid else {}), "Unexpected Clean Fur")
    return resident


def audit_field(folder, mode, log, supplied, herbalist, shower):
    initial = mode == "field"
    require(re.findall(r"^wildfire_ash_pickup (.+)$", log, re.M) ==
            (["cell=9078 units=1 band=5"] if initial else []), "Missing or extra field pickup")
    oil = (herbalist, "Inventory:Manufactory", "WildfireSunflowerOil", 1)
    if initial:
        require(soap_stock(supplied) == [oil], "Expected just oil at the workshop")
        gathered = world(folder/"gathered.timber")[1]
    else:
        opening = world(folder/"opening.timber")[1]
        require("SHOWER restored decided=False paid=False" in log and
                soap_stock(supplied) == soap_stock(opening), "Lost stock or undecided visit")
        gathered = supplied
    flag = at(gathered, "GathererFlag.Folktails", 29, 32, 3)
    stock = (flag["Id"], "Inventory:Wildfire.FertileAshOutput", "ContaminatedAsh", 1)
    require(soap_stock(gathered) == sorted([oil, stock]), "Gatherer stock mismatch")
    for name in ("supplied", "gathered" if initial else "opening"):
        require(not Reading(folder/(name+".timber")).air[9078] & 0x7e00, "Unexpected field residue")
    # Check the first visitor independently of who happens to be there at delivery.
    first = gathered[shower]["Components"]["Wildfire.ShowerVisit"]
    received = world(folder/"received.timber")[1]
    require(not first["Paid"] and first["Resident"] in fur(received, "WetFur") and
            not fur(received, "WildfireCleanFur"), "Unexpected first wash")


def audit_supply(folder, mode, log):
    def save(name):
        return world(folder/(name + ".timber"))[1]
    supplied = save("supplied")
    shower, _ = dish(supplied)
    herbalist, = [key for key, e in supplied.items() if e["Template"] == "Herbalist.Folktails"]
    require(supplied[herbalist]["Components"]["Manufactory"]["CurrentRecipe"] == "WildfireSoap",
            "Soap recipe lost")
    if mode in ("workshop", "field", "gathered"):
        ingredients = supplied
        ash = "WildfireAsh"
        if mode != "workshop":
            ash = "ContaminatedAsh"
            audit_field(folder, mode, log, supplied, herbalist, shower)
            ingredients = save("received")
        require(soap_stock(ingredients) == [(herbalist, "Inventory:Manufactory", good, 1)
                                          for good in (ash, "WildfireSunflowerOil")], "Unexpected ingredients")
        require(soap_stock(save("made")) == [(herbalist, "Inventory:Manufactory", "WildfireSoap", 1)],
                "Inputs did not become exactly one bar")
    else:
        require("SHOWER restored decided=True paid=False" in log, "Wash restarted")
        require(soap_stock(supplied) == soap_stock(save("opening")), "Stock changed at restart")
    delivered = supplied if mode == "resume" else save("delivered")
    require(soap_stock(delivered) == [(shower, "Inventory:Wildfire.SoapDish", "WildfireSoap", 1)],
            "Missing or extra bar on delivery")
    # Native schedules may leave the shower empty for the delivery after a reload.
    occupied = "Wildfire.ShowerVisit" in delivered[shower]["Components"]
    if occupied:
        first = active_visit(delivered, shower, False)
    else:
        require(mode in ("field", "gathered") and not fur(delivered, "WildfireCleanFur"),
                "Expected a wash in progress")
        first, = fur(delivered, "WetFur")
    if mode != "resume":
        carried = supplied if mode == "transit" else save("carried")
        (carrier, kind, good, amount), = soap_stock(carried)
        require((kind, good, amount) == ("GoodCarrier", "WildfireSoap", 1), "Unexpected cargo")
        reservation = carried[carrier]["Components"]["GoodReserver"]["CapacityReservation"]
        require(reservation["Inventory"] == shower + ":Wildfire.SoapDish" and
                reservation["GoodAmount"] == {"Good": good, "Amount": amount}, "Wrong destination")
        if occupied:
            require(active_visit(carried, shower, False) == first, "Visitor changed during delivery")
        else:
            require("Wildfire.ShowerVisit" not in carried[shower]["Components"] and
                    not fur(carried, "WildfireCleanFur"), "Unobserved visit during delivery")
    used = save("used")
    (second, points), = fur(used, "WildfireCleanFur").items()
    require(not soap_stock(used) and second != first and points == 1 and
            {first, second} <= fur(used, "WetFur").keys() and "SHOWER workshop complete" in log,
            "Unexpected use")
    building = used[shower]["Components"]
    if "Wildfire.ShowerVisit" in building:
        require(active_visit(used, shower, True) == second, "Wrong paid visitor")
    else:
        # A visitor may exit on the next native tick before the rendered frame.
        # Require the ordered exit and a newly wet resident still on the shower tile.
        pos = used[second]["Components"]["Character"]["Position"]
        tile = building["BlockObject"]["Coordinates"]
        require(re.search(r"^SHOWER wet=[^ ]+ clean=1 stock=0 visits=\d+ washes=1\nSHOWER exit$",
                          "\n".join(re.findall(r"^SHOWER .+$", log, re.M)), re.M) and
                second not in fur(delivered, "WetFur") and
                (int(pos["X"]), int(pos["Z"]), int(pos["Y"])) == (tile["X"], tile["Y"], tile["Z"]),
                "Paid visitor missing without evidence of immediate exit")
    print(mode, "verified. Delivered", "during a wash." if occupied else "between visits.",
          "Next visitor clean, no stock left.")


def audit_visits(folder, log):
    _, supplied = world(folder/"supplied.timber")
    shower, stock = dish(supplied)
    require(stock == [{"Good": "WildfireSoap", "Amount": 1}], "Expected one bar")
    require(not fur(supplied, "WetFur") and not fur(supplied, "WildfireCleanFur"), "Initial needs changed")
    first = None
    for index in (1, 2):
        _, residents = world(folder/f"shower-{index}.timber")
        require(dish(residents) == (shower, []), "Unexpected soap stock or different shower")
        visitor, = [key for key, e in residents.items()
                    if e["Components"].get("BehaviorManager", {}).get("RunningBehavior") ==
                    shower + ":AttractionNeedBehavior"]
        require(visitor in supplied and visitor in fur(residents, "WetFur"), "Visitor did not get wet")
        if index == 1:
            first = visitor
        else:
            require(visitor != first, "Same visitor")
        clean = fur(residents, "WildfireCleanFur")
        require(list(clean) == [first] and (index == 2 or clean[first] == 1), "Unexpected Clean Fur")
    require(re.findall(r"^SHOWER wet=.+? visits=(\d+) washes=(\d+)$", log, re.M) ==
            [("1", "1"), ("2", "1")] and "SHOWER complete" in log, "Unexpected wash count")
    require(re.findall(r"^SHOWER picture=(\d+) bubbles=(\w+)$", log, re.M) ==
            [("1", "True"), ("2", "False")] and all((folder/f"wash-{i}.png").is_file() for i in (1, 2)),
            "Expected a picture of each wash with bubbles on the first only")
    print("Two autonomous visits. One bar spent, both wet, only the first clean.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
