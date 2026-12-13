"""Two planned burns at the same Iron Teeth dawn. Report matched plant outcomes."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import digest, require
from grove import audit, SITES, STOCK_DAWN, timing, wind
from plume import contaminated, dead


def world(file):
    with zipfile.ZipFile(file) as archive:
        return json.loads(archive.read("world.json"))


def verify_pair(east, west):
    for part in ("Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll", "ComputeShaders/wildfire_compute_mac"):
        require(digest(east / "probe" / part) == digest(west / "probe" / part), "Different builds: " + part)
    starts = []
    for folder, reversed_wind in [(east, False), (west, True)]:
        require((folder / "reverse-wind").exists() == reversed_wind and
                all((folder / tag).exists() for tag in ("tainted-oaks", "review-grove", "reserve", "review.png")),
                "Expected the paired five-charge previews")
        require(timing(folder) == 3 and (folder / "reserve").read_text() == "5", "Expected five charges at normal speed")
        starts.append(world(folder / "copy" / (folder.name + ".timber")))
    heading = starts[1]["Singletons"]["WindService"]["WindDirection"]
    for axis in "XY":
        heading[axis] *= -1
    require(starts[0] == starts[1], "More than wind direction changed between starts")


def plants(file, kind):
    # Mature trees may have no saved Growable component. Match by template,
    # including the pine and birch stands adjoining the oaks on this map.
    templates = ("Oak", "Pine", "Birch") if kind == "Trees" else (kind,)
    return {e["Id"]: e["Components"] for e in world(file)["Entities"] if e["Template"] in templates}


def check_preview(folder):
    # Kohlrabi is the only planted crop around this specific grove.
    # The five occupied columns are the only toxic sources on this fresh save.
    first = folder / "fire-597.timber"
    direction = wind(first)["WindDirection"]
    counts = []
    cohort = {}
    for kind in ("Kohlrabi", "Trees"):
        nearby = downwind = 0
        for key, plant in plants(first, kind).items():
            if dead(plant):
                continue
            p = plant["BlockObject"]["Coordinates"]
            deltas = [(p["X"] - i%128, p["Y"] - i//128%128) for i in SITES]
            local = [(x, y) for x, y in deltas if x*x + y*y <= 100]
            if not local:
                continue
            exposed = any(x * direction["X"] > y * direction["Y"] for x, y in local)
            nearby += 1
            downwind += exposed
            cohort[key] = (kind, p, exposed)
        counts.extend([nearby, downwind])
    line, = re.findall(r"^GROVE_REVIEW (.+)$", (folder / "game.log").read_text(), re.M)
    c, d, t, w = counts
    require(f"nearby={c} downwind={d} trees={t} treesDownwind={w} tainted=True" in line and
            f"Downwind crops: {d} of {c}" in line and f"Downwind trees: {w} of {t}" in line,
            "Review disagreed with the next saved field or was not localized")
    print("Independent counts, crops and trees (total, downwind)", counts)
    return cohort


def follow(folder, cohort):
    # The graphic uses local coordinates. Never export native identifiers.
    rows = {key: [p["X"] - 53, 66 - p["Y"], int(kind == "Trees"), int(exposed)]
            for key, (kind, p, exposed) in cohort.items()}
    for age in (40, 100, 200):
        saved = {e["Id"]: e["Components"] for e in world(folder / f"fire-{597 + age}.timber")["Entities"]
                 if e["Id"] in rows}
        # Mature plants may disappear while workers harvest. Never infer
        # either survival or death for a missing identity.
        for key in rows.keys() - saved.keys():
            rows[key].append(3)
        for key, plant in saved.items():
            require(plant["BlockObject"]["Coordinates"] == cohort[key][1], "A matched plant moved")
            rows[key].append(2 if dead(plant) else int(contaminated(plant) > 0))
        for kind in ("Kohlrabi", "Trees"):
            group = [plant for key, plant in saved.items() if cohort[key][0] == kind]
            print(age, kind, "present", len(group), "living with damage", sum(not dead(p) and contaminated(p) > 0 for p in group),
                  "dead", sum(dead(p) for p in group),
                  "dead at full contamination", sum(dead(p) and contaminated(p) == 1 for p in group))
    return sorted(rows.values())


def compare(east, west, dawn):
    require(digest(dawn) == STOCK_DAWN, "Use the dawn that imported clean logs at both flags")
    verify_pair(east, west)
    maps = []
    for folder in east, west:
        audit(folder, dawn)
        cohort = check_preview(folder)
        plants_here = {key: (kind, p) for key, (kind, p, _) in cohort.items()}
        if not maps:
            original = plants_here
        else:
            require(original == plants_here, "Different plants in the two previews")
        maps.append(follow(folder, cohort))
    return maps


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
