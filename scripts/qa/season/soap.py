"""Distinguish the paused need check from autonomous visits to the same shower."""
from pathlib import Path
import re
import sys

from check import check_archive, digest, require
from deck import world


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Changed source")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    if (folder/"soap").read_text() == "visit":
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
