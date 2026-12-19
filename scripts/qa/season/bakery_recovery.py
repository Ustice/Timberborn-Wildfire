"""Follow the surviving stock of a damaged Bakery through native salvage and a full-cost replacement."""
import re
import sys
from pathlib import Path

from bakery import stock
from check import Reading, check_archive, check_package, digest, observed_steps, require
from cooling import check_elapsed
from deck import at
from factory import read_world
from rebuild import audit as check_order, world
from warehouse import check_restart
from warehouse_bell import building_damage


def production(folder, source, log):
    opening, paid, bread = [folder/f"{name}.timber" for name in ("opening", "paid", "bread")]
    check_restart(read_world(source), read_world(opening))
    check_elapsed(Reading(opening, 128), Reading(bread, 128), observed_steps(folder, log))
    order = at(world(source)[1], "Bakery.Folktails", 49, 42, 5)
    owner = order["Id"]
    for save in (opening, paid, bread):
        rows = world(save)[1]
        building = rows[owner]["Components"]
        require(building["BlockObject"] == order["Components"]["BlockObject"], "Bakery moved")
        require(building["Manufactory"]["CurrentRecipe"] == "Bread", "Recipe changed")
        require(building["WorkplacePriority"]["Priority"] == "VeryHigh", "Lost staffing priority")
        require("structure:entity:" + owner not in building_damage(read_world(save)), "Damage followed the order")
        if save == opening:
            require("ConstructionSite" in building, "Construction skipped on load")
            continue
        require("ConstructionSite" not in building, "Bakery still under construction")
        goods = building["Inventory:ConstructionSite"]["Storage"]["Goods"]
        require({g["Good"]: g["Amount"] for g in goods} == {"Gear": 10, "Log": 15, "Plank": 15}, "Wrong cost")
    require(stock(rows, owner).get("Bread", 0) > 0, "Production did not restart")
    print("Reloaded the empty site. Builders paid the full cost and the Bakery made bread.")


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong Bakery copy")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    if (folder/"bakery").read_text() == "production":
        return production(folder, source, log)
    rows = world(source)[1]
    owner = at(rows, "Bakery.Folktails", 49, 42, 5)["Id"]
    original = stock(rows, owner)
    require(set(original) == {"Bread", "WheatFlour"} and min(original.values()) > 0, "Expected surviving goods")
    damage = building_damage(read_world(source))
    require(damage.get("structure:entity:" + owner, 0) > 0, "No Bakery damage")
    opening, stocked, ordered = [folder/f"{name}.timber" for name in ("opening", "stocked", "ordered")]
    for save in (opening, stocked):
        require(building_damage(read_world(save)) == damage, "Damage changed before replacement")
        current = world(save)[1]
        require(stock(current, owner) == original, "Bakery stock edited")
        for x, y, good in ((45, 44, "WheatFlour"), (43, 47, "Bread")):
            warehouse = at(current, "LargeWarehouse.Folktails", x, y, 5)
            goods = warehouse["Components"]["Inventory:Stockpile"]["Storage"]["Goods"]
            require(goods == [dict(Good=good, Amount=1200)], "Warehouse no longer full")
    # Both saves can now be made before the first unpaused tick.
    start, end = Reading(opening, 128), Reading(ordered, 128)
    if start.time == end.time:
        require((folder / "player-dispatch.tsv").read_bytes() == b"", "Dispatch while paused")
        check_elapsed(start, end, [])
    else:
        check_elapsed(start, end, observed_steps(folder, log))
    check_order(stocked, ordered, folder/"game.log", 128, salvage=True)
    before = world(stocked)[1][owner]["Components"]
    site = at(world(ordered)[1], "Bakery.Folktails", 49, 42, 5)["Components"]
    for key in ("Workplace", "WorkplaceWorkerType", "WorkplacePriority", "Wildfire.FireBrigadeWorkplace", "HaulPrioritizable"):
        require(before.get(key) == site.get(key), f"Lost {key}")
    require(site["WorkplacePriority"]["Priority"] == "VeryHigh", "Priority test did not exercise an override")
    machine = site["Manufactory"]
    require(before["Manufactory"]["CurrentRecipe"] == machine["CurrentRecipe"] == "Bread", "Lost recipe")
    require(not machine["ProductionProgress"] and not machine["IngredientsConsumed"] and not machine.get("FuelRemaining"),
            "Replacement inherited a batch or fuel")
    print("Cleared", original, "through native salvage. Recipe retained. No stock, fuel or work transferred.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
