"""Check a native restart after the warehouse incident and observe the following day."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection, summarize
from district_weather import read_wind
from factory import read_world
from damage import building_damage


def persistent_components(world):
    components = {}
    owners = set()
    for entity in world["Entities"]:
        require(entity["Id"] not in owners, "Duplicate entity in paused warehouse save")
        owners.add(entity["Id"])
        for name, value in entity["Components"].items():
            key = (entity["Id"], entity["Template"], name)
            if name.startswith("Wildfire"):
                components[key] = value
            # The hauler owns the goods. Its reservations describe promises,
            # so compare them separately even before a pickup.
            elif name in ("GoodCarrier", "GoodReserver") and value:
                components[key] = value
            elif name.startswith("Inventory:"):
                goods = value.get("Storage", {}).get("Goods", [])
                if goods:
                    components[key] = sorted((item["Good"], item["Amount"]) for item in goods)
    return components


def check_restart(original, reopened):
    # Include the original packed field, phase, damage, ash and individual health records.
    require(original["Singletons"]["WildfireRuntime"] == reopened["Singletons"]["WildfireRuntime"],
            "Wildfire runtime changed during paused reload")
    before, after = persistent_components(original), persistent_components(reopened)
    if before == after:
        return
    changed = sorted({key[2] for key in before.keys() | after.keys() if before.get(key) != after.get(key)})
    raise ValueError(f"Changed components during paused reload: {', '.join(changed)}")


def check_day(folder, source, day):
    check_archive(folder)
    require(source.name == "end.timber" and digest(source) == digest(folder/"copy"/(folder.name+".timber")),
            "The colony differs from the original dawn save")
    log = (folder/"game.log").read_text()
    require(f"SEASON finished day={day+1}\n" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete or failed watch")
    before, opened, end = [Reading(f, 128) for f in (source, folder/"opening.timber", folder/"end.timber")]
    require(before.time == opened.time == day*768 and end.time == (day+1)*768 and before.seed == opened.seed == end.seed,
            "Wrong settlement clock or seed")
    check_restart(read_world(source), read_world(opened.path))
    observed = observed_steps(folder, log)
    check_elapsed(opened, end, observed)
    return log, opened, end, observed


def audit(folder, source):
    mode = (folder/"warehouse").read_text()
    require(mode == (source.parent/"factory-day").read_text() and mode.startswith("paper"),
            "Expected a warehouse fire")
    log, opened, end, observed = check_day(folder, source, 453)
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [tick for _, tick in observed] and fields[end.tick] == projection(end),
            "Missing or incorrect committed observations")
    read_wind((folder/"wind.tsv").read_text(), fields, False)
    states = [summarize(projection(opened)), *map(summarize, fields.values())]
    for key in ("fire", "flash", "smoke", "heat", "ash_tiles", "ash_units"):
        values = [s[key] for s in states]
        print(key, "opening", values[0], "peak", max(values), "last active step",
              max((i for i, value in enumerate(values) if value), default=None), "dawn", values[-1])
    require(len(states) > 60 and all(not any(s[key] for key in ("fire", "flash", "smoke", "heat"))
                                     for s in states[-60:]), "Did not stay cold through dawn")
    damage = building_damage(read_world(opened.path))
    print("Damaged structures and stockpiles", len(damage), "damage units", sum(hit.points for hit in damage.values()))
    markers = re.findall(r"^DISTRICT markers tick=(\d+) hot=(\d+) icons=\d+ repair=(\d+) icons=\d+ paths=(\d+)$",
                         log, re.M)
    require(markers and markers[0][0] == "0" and markers[-1] == ("450", "0", str(len(damage)), "0"),
            "Cold selections do not match saved damage")
    require(damage and damage == building_damage(read_world(end.path)),
            "Damage changed during the following day")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
