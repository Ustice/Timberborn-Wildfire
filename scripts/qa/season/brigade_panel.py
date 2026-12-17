"""Match selected workers' panel text to actual saved brigade equipment."""
from pathlib import Path
import re
import sys

from bell_resume import crew
from check import check_archive, check_package, digest, require
from district import world


def audit(folder, source):
    check_archive(folder)
    check_package(folder, "SeasonObserver")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Wrong source")
    mode = (folder / "brigade-panel").read_text()
    require(mode in ("before", "after", "find", "markers", "reserve"), "Unknown replay")
    trips, _, _, staff, _ = crew(folder / "opening.timber")
    require(trips == crew(source)[0], "Active buckets changed on reload")
    require(staff == ["96302ec6-7c0e-4511-9a95-a77365ade10c"], "Wrong keeper")
    require(trips["80f91d477469491fa1333396f26d106f"][0]["Phase"] == 4, "Wrong fetching worker")
    actor = "447cfe69-2f49-4b6e-b971-7ca167fc32b2"
    require(trips[actor.replace("-", "")][0]["Phase"] == 6, "Missing saved delivery")
    for name in ("return", "end"):
        entities = world(folder / (name + ".timber"))["Entities"]
        c = next(e["Components"] for e in entities if e["Id"] == actor)
        goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        trip = c.get("Wildfire.BorrowedDutyExecutor", {})
        if name == "return":
            require(trip.get("Phase") == 3 and trip.get("ReturnOnly") and goods == [{"Good": "Water", "Amount": 1}],
                    "Expected a cancelled delivery with one unused bucket")
        else:
            require(not goods and not trip.get("Phase"), "Equipment still in use after release")
    log = (folder / "game.log").read_text()
    require("Exception:" not in log and "wildfire_brigade_bucket status=unavailable" not in log, "Runtime failure")
    if mode in ("find", "markers", "reserve"):
        require(f"BRIGADE found={actor}" in log.splitlines(), "Bell did not select the loaded volunteer")
        require((folder / "duty-bell.png").stat().st_size > 0, "Missing bell panel")
    if mode == "reserve":
        for checkpoint in ("opening", "return", "end"):
            entities = world(folder / (checkpoint + ".timber"))["Entities"]
            bell, = [e["Components"]["Wildfire.FireBell"] for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
            require(not bell["AllowTankWater"], "The panel trial changed the backup policy")
        require("BRIGADE reserve=District tanks with spare water · 4" in log.splitlines(),
                "Unexpected tank survey")
    if mode in ("markers", "reserve"):
        check_markers(log, {"keeper": (0, 0), "fetch": (1, 0), "bell": (2, 1),
                            "loaded": (0, 1), "return": (0, 1), "idle": (0, 0)})
    expected = [
        ("keeper", "Idle", "Bell keeper · Calls volunteers from the bell."),
        ("fetch", "FetchingWater", "Fire brigade · Fetching water with an empty bucket."),
        ("loaded", "ApproachingFire", "Fire brigade · Delivering 1 bucket of water."),
        ("return", "Returning", "Fire brigade · Returning 1 unused bucket of water."),
        ("idle", "Idle", "hidden"),
    ]
    check_panels(folder, log, expected, mode == "before")
    print("Brigade panel", mode, "verified keeper, fetching, loaded, unused water return and release")


def check_markers(log, expected):
    observed = re.findall(r"^BRIGADE_PINS (\w+) empty=(\d+) full=(\d+) visible=(\d+)$", log, re.M)
    require([(tag, int(e), int(f), int(n)) for tag, e, f, n in observed] ==
            [(tag, e, f, e + f) for tag, (e, f) in expected.items()], "Wrong volunteer markers")
    for tag, counts in expected.items():
        if sum(counts) != 1:
            continue
        distance = re.search(rf"^PIN_TARGET {tag} distance=([0-9.]+) ", log, re.M)
        require(distance and float(distance[1]) <= 5, f"Marker missed the visible {tag} worker")


def check_panels(folder, log, expected, legacy=False):
    for tag, phase, text in expected:
        duty = "hidden" if legacy else text
        cargo = "Carrying: nothing" if duty == "hidden" else "hidden"
        require(f"BRIGADE {tag} phase={phase} cargo={cargo} duty={duty}" in log.splitlines(),
                f"Unexpected {tag} display")
        require((folder / f"duty-{tag}.png").stat().st_size > 0, f"Missing {tag} panel")


def check_delivery(folder, log, rows):
    if (folder / "delivery-panel").read_text() == "markers":
        check_markers(log, {"fetch": (1, 0), "loaded": (0, 1), "empty": (1, 0), "idle": (0, 0)})
    views = re.findall(r"^DELIVERY (\w+) actor=([0-9a-f]{32}) view=(\w+)$", log, re.M)
    require([v[0] for v in views] == ["fetch", "loaded", "empty", "idle"] and
            [v[2] for v in views] == ["Empty", "Full", "Empty", "Hidden"] and
            len({v[1] for v in views}) == 1, "Bucket display did not follow one volunteer")
    actor = views[0][1]
    # The warehouse audit independently checks each application against the paid water ledger.
    trip = [row for row in rows if row[1] == actor]
    require(trip and trip[0][2] == "FetchingWater", "Missing collection")
    idle = next((i for i, row in enumerate(trip) if row[2] == "Idle"), None)
    require(idle and any(r[2:4] == ("Returning", "False") and r[6] != "-" for r in trip[:idle]),
            "Selected volunteer never threw the bucket")
    check_panels(folder, log, [
        ("fetch", "FetchingWater", "Fire brigade · Fetching water with an empty bucket."),
        ("loaded", "ApproachingFire", "Fire brigade · Delivering 1 bucket of water."),
        ("empty", "Returning", "Fire brigade · Returning with an empty bucket."),
        ("idle", "Idle", "hidden"),
    ])
    print("Selected volunteer delivered water, returned empty and left brigade duty")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
