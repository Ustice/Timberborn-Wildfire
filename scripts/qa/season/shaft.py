"""One refused and one paid replacement in the cooled warehouse district."""
from pathlib import Path
import sys

from check import Reading, check_archive, check_package, digest, require
from deck import at
from factory import read_world
from rebuild import check_order, check_paused, world
from warehouse import check_day, check_restart
from warehouse_bell import building_damage


def gears(entities):
    stock = at(entities, "LargeWarehouse.Folktails", 80, 72, 5)
    goods = stock["Components"]["Inventory:Stockpile"]["Storage"]["Goods"]
    return stock["Id"], sum(g["Amount"] for g in goods if g["Good"] == "Gear")


def reopen(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong dawn copy")
    require("SHAFT finished connection restored" in (folder/"game.log").read_text(), "Lost connection")
    opened, after = folder/"opening.timber", folder/"reconciled.timber"
    check_restart(read_world(source), read_world(opened))
    prior, first = Reading(opened, 128), Reading(after, 128)
    require(prior.time == 455*768 and first.tick == prior.tick+1, "Expected one step after day 455 dawn")
    _, original = world(source)
    _, current = world(after)
    for x in (95, 96, 97):
        shaft = at(original, "VerticalPowerShaft.Folktails", x, 62, 6)
        require(shaft == at(current, shaft["Template"], x, 62, 6), "Shaft or backing changed on reload")
        require(bool(first.cells[x + 128*62 + 128*128*6] & 15) == (x == 96), "Restored wrong fuel")
    require(building_damage(read_world(source)) == building_damage(read_world(after)), "Damage shifted on reload")
    print("Restored paid span, both links, adjacent damage and fuel through first dispatch")


def audit(folder, source):
    if (folder/"shaft").read_text() == "reopen":
        return reopen(folder, source)
    log, start, end, _ = check_day(folder, source, 454)
    opening = start.path
    before = world(opening)
    require(before == world(folder/"refused.timber"), "Stack refusal changed the district")
    paid = at(before[1], "VerticalPowerShaft.Folktails", 96, 62, 6)
    site = check_order(before, world(folder/"ordered.timber"), log)
    check_paused(start, Reading(folder/"ordered.timber", 128))
    require(site["Template"] == paid["Template"] and site["Components"]["BlockObject"] ==
            paid["Components"]["BlockObject"], "Replaced the wrong shaft")
    require("SHAFT replacement connected on both sides" in log, "No native reconnection")
    damage = building_damage(read_world(opening))
    warehouse, initial = gears(before[1])
    require("stockpile:entity:" + warehouse in damage, "Expected damaged gear storage")
    del damage["structure:entity:" + paid["Id"]]
    for name in ("built", "end"):
        save = folder/(name+".timber")
        _, entities = world(save)
        if name == "built":
            require(gears(entities) == (warehouse, initial-1), "Did not draw one gear from damaged storage")
        replacement = entities[site["Id"]]
        require("ConstructionSite" not in replacement["Components"] and
                replacement["Components"]["BlockObject"] == paid["Components"]["BlockObject"],
                "Wrong placement or incomplete shaft")
        backing = replacement["Components"]["Inventory:ConstructionSite"]["Storage"]["Goods"]
        require(sorted((g["Good"], g["Amount"]) for g in backing) == [("Gear", 1), ("Log", 2), ("Plank", 2)],
                "Shaft did not pay its full cost")
        require(damage == building_damage(read_world(save)), "Unrelated damage changed")
    cell = 96 + 128*62 + 128*128*6
    require(not any(start.cells[i] & 15 for i in range(cell-1, cell+2)) and
            [bool(end.cells[i] & 15) for i in range(cell-1, cell+2)] == [False, True, False],
            "Only the paid shaft should regain fuel")
    print("Stack refused. Replaced one damaged shaft and reconnected both neighbors.", len(damage), "damaged left.")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
