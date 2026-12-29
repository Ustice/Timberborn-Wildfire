"""Track field ash through production, delivery and use, including mid-job reloads."""
from collections import Counter
from pathlib import Path
import argparse
import json
import re

from ash_trip import check_carry_walk, flag_trip, worker_progress
from check import Reading, check_archive, check_player, digest, require
from deck import at, world


BATCH_MODES = ("batch", "mill", "chain", "supply", "paid", "suds")


def audit_captures(folder, mode):
    if mode in BATCH_MODES:
        require((folder/"suds.png").is_file(), "Missing paid wash capture")
    if mode == "suds":
        require(len(list(folder.glob("rise-*.png"))) >= 6, "Missing shower sequence")
    if mode in ("visit", "visitors"):
        for visit in (1, 2):
            require((folder/f"wash-{visit}.png").is_file(), f"Missing capture of visit {visit}")


def audit(folder, source, *, state_only=False):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    mode = (folder/"soap").read_text()
    audit_gameplay(folder, source, log, mode)
    if state_only:
        print("Capture checks skipped.")
    else:
        audit_captures(folder, mode)


def audit_gameplay(folder, source, log, mode):
    if mode in BATCH_MODES:
        return audit_batch(folder, source, log, "paid" if mode == "suds" else mode)
    if mode in ("workshop", "resume", "transit", "field", "gathered"):
        if mode == "gathered":
            require(soap_stock(world(source)[1]) == soap_stock(world(folder/"opening.timber")[1]),
                    "Restart changed physical goods")
        audit_supply(folder, mode, log)
        return
    if mode == "herbalist":
        audit_package(folder, log)
        require(re.findall(r"^STOCK_REVIEW (\w+) lines=(\d+)$", log, re.M) ==
                [("herbalist", "3"), ("reduced", "2"), ("reselected", "2")], "Incomplete workshop review")
        require("HERBALIST complete" in log, "Missing recipe change")
        print("Herbalist checked through stock changes, reselection and a recipe change.")
        return
    if mode == "visitors":
        audit_package(folder, log)
        require("disabled shower bubbles" not in log and "SUDS complete" in log, "Missing animation")
        audit_visits(folder, log, packaged=True)
        return
    if mode == "visit":
        audit_visits(folder, log)
        return
    recipe = json.loads((folder/"probe/Recipes/Recipe.WildfireSoap.blueprint.json").read_text())["RecipeSpec"]
    legacy = any(item["Id"] == "WildfireAsh" for item in recipe["Ingredients"])
    require(re.findall(r"^SOAP (.+)$", log, re.M) == [
        "WildfireSunflowerOil inputs=SunflowerSeeds",
        "WildfireSoap inputs=WildfireSunflowerOil,WildfireAsh" if legacy else
        "WildfireSoap inputs=ContaminatedAsh,WildfireSunflowerOil,Water",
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


def audit_package(folder, log):
    check_player(folder, "player-package.json" if (folder/"player-package.json").exists() else "soap-package.json")
    require(not re.search(r"^SHOWER (enter|exit|restored|wet)", log, re.M), "Private visit trace enabled")


def field_balance(file, stock):
    air = Reading(file).air
    deposits = {}
    for i, maximum in ((8978, 1), (9028, 3), (9078, 3), (9128, 3)):
        units, band = (air[i] >> 9) & 7, (air[i] >> 12) & 7
        require(units <= maximum and band == (5 if units else 0), "Contamination changed at " + file.stem)
        deposits[i] = units
    require(sum(deposits.values()) + sum(n for _, _, good, n in stock if good == "ContaminatedAsh") == 10,
            "Lost or duplicated field material at " + file.stem)
    return deposits


def audit_collection(folder, flag):
    for name in ("gathered", "milled", "received"):
        file = folder/(name+".timber")
        stock = soap_stock(world(file)[1])
        deposits = field_balance(file, stock)
        if name == "gathered":
            require(sum(deposits.values()) == 9 and (flag, "Inventory:Wildfire.FertileAshOutput", "ContaminatedAsh", 1)
                    in stock, "Expected first pickup at gatherer")


def active_supply(file, herbalist):
    """An ash gatherer is mid-job while another resident carries ash to the Herbalist."""
    rows = world(file)[1]
    stock = soap_stock(rows)
    deposits = field_balance(file, stock)
    flag = at(rows, "GathererFlag.Folktails", 29, 32, 3)["Id"]
    worker, = [key for key, e in rows.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    work = rows[worker]["Components"]
    job = flag_trip(worker, work, "ContaminatedAsh")
    require(job["Phase"] == 2 and job["Hours"] > 0 and job["Workplace"] == flag and
            job["AshContamination"] == 5 and deposits.get(job["Cell"], 0) > 0,
            "Expected a partly harvested contaminated deposit")
    (carrier, amount), = [(key, n) for key, kind, good, n in stock
                          if kind == "GoodCarrier" and good == "ContaminatedAsh"]
    courier = rows[carrier]["Components"]
    check_supply_walk(carrier, courier, herbalist, amount)
    mill, = [key for key, e in rows.items() if e["Template"] == "Gristmill.Folktails"]
    require((mill, "Inventory:Manufactory", "WildfireSunflowerOil", 1) in stock, "Oil not ready")
    return worker, job, worker_progress(work), carrier, worker_progress(courier), stock, deposits


def check_supply_walk(carrier, courier, herbalist, amount):
    check_carry_walk(carrier, courier)
    goods = {"Good": "ContaminatedAsh", "Amount": amount}
    require(amount > 0 and courier["GoodCarrier"]["CarriedGood"] == {"GoodAmount": goods, "Type": "Unavailable"},
            "Wrong workshop cargo")
    slot = {"Inventory": herbalist + ":Manufactory", "GoodAmount": goods, "FixedAmount": True, "ConsumeGood": False}
    require(courier.get("GoodReserver") == {"CapacityReservation": slot}, "Missing ash delivery reservation")


def soap_workshop(entity):
    building = entity["Components"]
    require(building["Manufactory"]["CurrentRecipe"] == "WildfireSoap", "Recipe changed")
    goods = building.get("Inventory:Manufactory", {}).get("Storage", {}).get("Goods", [])
    return Counter({g["Good"]: g["Amount"] for g in goods})


def audit_batch(folder, source, log, mode):
    def read(name):
        return world(folder/(name+".timber"))[1]

    supplied = read("supplied")
    shower, _ = dish(supplied)
    herbalist, = [key for key, e in supplied.items() if e["Template"] == "Herbalist.Folktails"]
    bar = "WildfireSoap"
    def balance(rows, bars):
        require(soap_stock(rows) == [(shower, "Inventory:Wildfire.SoapDish", bar, bars)], "Unexpected soap stock")
        require(workshop(rows)["Badwater"] == 1, "Pollutant not retained in workshop")

    def workshop(rows):
        return soap_workshop(rows[herbalist])

    packaged = mode in ("chain", "supply") or (folder/"soap-package.json").exists() or (folder/"player-package.json").exists()
    if packaged:
        audit_package(folder, log)
    if packaged and mode in ("paid", "supply"):
        previous = Reading(source)
        for name in ("opening", "supplied"):
            current = Reading(folder/(name+".timber"))
            require((previous.seed, previous.tick, previous.phase, previous.cells, previous.air) ==
                    (current.seed, current.tick, current.phase, current.cells, current.air),
                    "Fire or airborne material changed on reload")
    if mode == "supply":
        reference = active_supply(source, herbalist)
        for name in ("opening", "supplied"):
            require(active_supply(folder/(name+".timber"), herbalist) == reference,
                    "Ash work or deliveries changed on reload")
    elif mode in ("batch", "mill", "chain"):
        flag = at(supplied, "GathererFlag.Folktails", 29, 32, 3)
        oil = (herbalist, "Inventory:Manufactory", "WildfireSunflowerOil", 1)
        starting = [(flag["Id"], "Inventory:Wildfire.FertileAshOutput", "ContaminatedAsh", 10)]
        if mode == "chain":
            starting = []
            audit_collection(folder, flag["Id"])
        if mode in ("mill", "chain"):
            mill, = [key for key, e in supplied.items() if e["Template"] == "Gristmill.Folktails"]
            def seeds(rows):
                return rows[mill]["Components"].get("Inventory:Manufactory", {}).get("Storage", {}).get("Goods", [])
            milled = read("milled")
            require(seeds(supplied) == [{"Good": "SunflowerSeeds", "Amount": 1}] and
                    seeds(milled) == [{"Good": "WildfireSunflowerOil", "Amount": 1}], "Expected one pressing")
        else:
            starting.append(oil)
        require(soap_stock(supplied) == sorted(starting), "Unexpected starting supplies")
        require(workshop(supplied)["Water"] == workshop(supplied)["Badwater"] == 0, "Unexpected workshop liquid")
    if mode != "paid":
        received = read("received")
        if mode == "supply":
            field_balance(folder/"received.timber", soap_stock(received))
        require(workshop(received)["ContaminatedAsh"] == 10, "Missing ash delivery")
        if mode == "batch":
            require(oil in soap_stock(received), "Lost supplied oil")
        made = read("made")
        require(soap_stock(made) == [(herbalist, "Inventory:Manufactory", bar, 4)] and
                workshop(made)["Badwater"] == 1, "Unexpected batch or missing effluent")
        delivered = read("delivered")
        balance(delivered, 4)
        require(not fur(delivered, "WildfireCleanFur"), "Premature effect")
        paid = read("paid")
        if not packaged:
            require(log.count("washes=1") == 1, "Unexpected number of purchases")
    else:
        paid = supplied
        for rows in (world(source)[1], read("opening")):
            balance(rows, 3)
            for need in ("WetFur", "WildfireCleanFur"):
                require(fur(rows, need) == fur(supplied, need), "Need changed on restart")
            for which in ("Wildfire.ShowerVisit", "Inventory:Wildfire.SoapDish"):
                require(rows[shower]["Components"][which] == paid[shower]["Components"][which], "Changed " + which)
        if not packaged:
            require("SHOWER restored decided=True paid=True" in log and "washes=1" not in log,
                    "Paid wash charged again or failed to resume")
    balance(paid, 3)
    visitor = active_visit(paid, shower, True)
    after = read("after")
    balance(after, 3)
    # Work from the loaded native clock. Reconstructing DayProgress can truncate one tick.
    start = folder/("supplied.timber" if mode == "paid" else "paid.timber")
    elapsed = Reading(folder/"after.timber").time - Reading(start).time
    clean = fur(after, "WildfireCleanFur")
    require(list(clean) == [visitor] and abs(clean[visitor] - (1 - elapsed * .4 / 768)) < .00001 and
            visitor in fur(after, "WetFur") and
            "Wildfire.ShowerVisit" not in after[shower]["Components"] and "SHOWER batch complete" in log,
            "Wash did not finish")
    print(mode, "verified. Three bars remain, one unit of badwater, one Clean Fur visitor.")


def audit_visits(folder, log, packaged=False):
    _, supplied = world(folder/"supplied.timber")
    shower, stock = dish(supplied)
    require(stock == [{"Good": "WildfireSoap", "Amount": 1}], "Expected one bar")
    require(not fur(supplied, "WetFur") and not fur(supplied, "WildfireCleanFur"), "Initial needs changed")
    first = None
    for index in (1, 2):
        _, residents = world(folder/f"shower-{index}.timber")
        require(dish(residents) == (shower, []), "Unexpected soap stock or different shower")
        if packaged:
            state = residents[shower]["Components"]["Wildfire.ShowerVisit"]
            require(state["Decided"] and state["Paid"] == (index == 1), "Unexpected wash decision")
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
    if not packaged:
        require(re.findall(r"^SHOWER wet=.+? visits=(\d+) washes=(\d+)$", log, re.M) ==
            [("1", "1"), ("2", "1")] and "SHOWER complete" in log, "Unexpected wash count")
    require(re.findall(r"^SHOWER picture=(\d+) bubbles=(\w+)$", log, re.M) ==
            [("1", "True"), ("2", "False")], "Expected bubbles on the first visit only")
    print("Two autonomous visits. One bar spent, both wet, only the first clean.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("source", type=Path)
    parser.add_argument("--state-only", action="store_true", help="Replay an archive without its screenshots")
    args = parser.parse_args()
    audit(args.folder, args.source, state_only=args.state_only)
