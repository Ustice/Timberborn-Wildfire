"""Check a paused rebuild order or a construction delivery across a reload."""
import base64
import json
import sys
import zipfile
from collections import Counter
from pathlib import Path

from check import Reading, require


STORAGE = {
    f"{size}{kind}.{faction}"
    for faction in ("Folktails", "IronTeeth")
    for kind in ("Tank", "Warehouse")
    for size in ("Small", "Medium", "Large")
} | {"SmallPile.Folktails", "LargePile.Folktails", "SmallIndustrialPile.IronTeeth", "LargeIndustrialPile.IronTeeth"}


def check_empty(components, *, original):
    for key, inventory in components.items():
        if not key.startswith("Inventory:") or (original and key == "Inventory:ConstructionSite"):
            continue
        require(not inventory.get("Storage", {}).get("Goods"),
                "Original still had stock" if original else "Replacement received stock")


def storage_preferences(components):
    return tuple(components.get(key, {}).get(field, default) for key, field, default in (
        ("SingleGoodAllower", "AllowedGood", None),
        ("HaulPrioritizable", "Prioritized", False),
        ("Emptiable", "IsMarkedForEmptying", False),
        ("GoodObtainer", "IsObtaining", False),
        ("GoodSupplier", "IsSupplying", False),
    ))


def read_save(file):
    with zipfile.ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = {e["Id"]: e for e in data["Entities"]}
    require(len(entities) == len(data["Entities"]), "Duplicate entity")
    return data["Singletons"], entities


def world(file):
    singletons, entities = read_save(file)
    return singletons["WildfireRuntime"], entities


def loose_stock(components):
    goods = Counter()
    for key, inventory in components.items():
        if not key.startswith("Inventory:") or key == "Inventory:ConstructionSite":
            continue
        for item in inventory.get("Storage", {}).get("Goods", ()):
            goods[item["Good"]] += item["Amount"]
    return goods


def check_resident_assignments(entities, *homes):
    for entity in entities.values():
        home = entity.get("Components", {}).get("Dweller", {}).get("Home")
        require(home not in homes, "A resident still references the retired home or unfinished site")


def check_workshop(prior, site):
    for key in ("Workplace", "WorkplaceWorkerType", "WorkplacePriority",
                "Wildfire.FireBrigadeWorkplace", "HaulPrioritizable"):
        require(prior.get(key) == site.get(key), f"Lost {key}")
    machine = site.get("Manufactory")
    require(machine is not None and machine.get("CurrentRecipe") == prior["Manufactory"].get("CurrentRecipe"),
            "Lost workshop recipe")
    require(not machine["ProductionProgress"] and not machine["IngredientsConsumed"] and not machine.get("FuelRemaining"),
            "Replacement inherited a batch or fuel")


def check_order(before, after, log, *, salvage=False):
    original, current = before
    replacement, changed = after
    removed, added = current.keys() - changed.keys(), changed.keys() - current.keys()
    if salvage:
        piles = {key for key in added if changed[key]["Template"] == "RecoveredGoodStack"}
        require(len(piles) == 1 and len(removed) == 1, "Expected one independent pile")
        contents = loose_stock(current[next(iter(removed))]["Components"])
        require(contents and loose_stock(changed[next(iter(piles))]["Components"]) == contents,
                "Lost, duplicated or refunded goods")
        added -= piles
    require(len(removed) == len(added) == 1, "Expected exactly one replacement")
    old, new = next(iter(removed)), next(iter(added))
    require(f"wildfire_owned_player_rebuild original={old} replacement={new} full_cost=True" in log,
            "Missing native replacement receipt")
    require(all(current[k] == changed[k] for k in current.keys() & changed.keys()), "Unrelated mutation or refund")
    check_resident_assignments(changed, old, new)
    require(current[old]["Template"] == changed[new]["Template"], "Template changed")
    prior, site = current[old]["Components"], changed[new]["Components"]
    require(prior["BlockObject"] == site["BlockObject"], "Placement changed")
    require(prior.get("PausableBuilding") == site.get("PausableBuilding"), "Pause preference changed")
    require("ConstructionSite" not in prior and prior.get("BlockObjectState", {}).get("Finished", True),
            "Original already under construction")
    require(not site["BlockObjectState"]["Finished"] and site["ConstructionSite"]["BuildTimeProgressInHours"] == 0,
            "Replacement must start unfinished at zero progress")
    if not salvage:
        check_empty(prior, original=True)
    check_empty(site, original=False)
    family = "stockpile" if current[old]["Template"] in STORAGE else "structure"
    if family == "stockpile":
        require(storage_preferences(prior) == storage_preferences(site), "Storage preferences changed")
    if "Manufactory" in prior:
        check_workshop(prior, site)
    target = base64.b64encode(f"{family}:entity:{old}".encode()).decode()
    records = original["Snapshot"].splitlines()[2:]
    hits = [line for line in records if line.startswith(f"BURN\t{target}\t")]
    require(len(hits) == 1 and int(hits[0].split("\t")[2]) > 0, "Missing original structure damage")
    records.remove(hits[0])
    if salvage:
        pile_key = base64.b64encode(f"recovered_stock:entity:{next(iter(piles))}".encode()).decode()
        records.append(f"BURN\t{pile_key}\t0\t0")
    require(Counter(records) == Counter(replacement["Snapshot"].splitlines()[2:]),
            "Expected only the replaced owner's damage record to retire")
    return changed[new]


def check_paused(before, after):
    require((before.tick, before.phase, before.time, before.seed, before.cells, before.air) ==
            (after.tick, after.phase, after.time, after.seed, after.cells, after.air), "Paused field changed")


def deliveries(entities, site):
    result = {}
    for worker, entity in entities.items():
        components = entity.get("Components", {})
        reservation = components.get("GoodReserver", {}).get("CapacityReservation", {})
        if reservation.get("Inventory") == site + ":ConstructionSite":
            cargo = components.get("GoodCarrier", {}).get("CarriedGood")
            result[worker] = (cargo, reservation)
    return result


def check_delivery_reload(saved, restored, site):
    require(site in saved and saved[site] == restored.get(site), "Construction site changed on reload")
    components = saved[site]["Components"]
    require("ConstructionSite" in components and not components.get("BlockObjectState", {}).get("Finished", True),
            "Expected an unfinished site")
    stock = components.get("Inventory:ConstructionSite", {}).get("Storage", {}).get("Goods", [])
    require(any(item["Amount"] > 0 for item in stock), "Expected materials already delivered")
    check_resident_assignments(saved, site)
    check_resident_assignments(restored, site)
    trips = deliveries(saved, site)
    require(any(cargo and cargo["GoodAmount"]["Amount"] > 0 and cargo["GoodAmount"] == reservation.get("GoodAmount")
                for cargo, reservation in trips.values()), "Expected a loaded builder with a matching reservation")
    require(trips == deliveries(restored, site), "Carrier, cargo or delivery reservation changed on reload")


def audit(before, after, game_log, size, *, salvage=False):
    site = check_order(world(before), world(after), game_log.read_text(), salvage=salvage)
    check_paused(Reading(before, size), Reading(after, size))
    print(site["Template"], "replacement started empty, other entities and fire fields unchanged")
    return site


if __name__ == "__main__":
    if len(sys.argv) == 6 and sys.argv[1] == "--delivery":
        before, after = map(Path, sys.argv[2:4])
        width = int(sys.argv[5])
        check_delivery_reload(world(before)[1], world(after)[1], sys.argv[4])
        check_paused(Reading(before, width), Reading(after, width))
        print("Paid materials, construction progress, delivery and paused fields match")
    elif len(sys.argv) == 5 and sys.argv[1] != "--delivery":
        audit(*map(Path, sys.argv[1:4]), int(sys.argv[4]))
    else:
        sys.exit("Expected before.timber after.timber game.log width or --delivery saved.timber reloaded.timber site-id width")
