"""Audit the paused Folktails content experiment without treating it as a real shower visit."""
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


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
