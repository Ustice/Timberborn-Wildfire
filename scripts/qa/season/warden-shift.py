"""Review the same in-range oak before and after a Warden's shift."""
import csv
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection, summarize


def world(path):
    with zipfile.ZipFile(path) as archive:
        return json.loads(archive.read("world.json"))


def crew(data):
    entities = data["Entities"]
    station, = [e for e in entities if e["Template"] == "Wildfire.WardenStation.IronTeeth"]
    worker, = [e for e in entities if e["Components"].get("Worker", {}).get("Workplace") == station["Id"]]
    goods = station["Components"]["Inventory:Wildfire.WardenStation"]["Storage"]["Goods"]
    require(goods == [{"Good": "Water", "Amount": 5}], "Expected five water at the review")
    return station["Id"], worker["Id"]


def check_break(save, review, loc):
    # Flood from this oak's base in the saved field, independent of the
    # native tool picker. Its occupied canopy connects to its own trunk.
    def fuel(x, y, z):
        if not (0 <= x < 128 and 0 <= y < 128 and 0 <= z < len(save.cells)//16384):
            return False
        cell = save.cells[x + 128*(y + 128*z)]
        return cell & 0x1000 and cell & 15

    def square(x, y, z, radius):
        for a in range(x-radius, x+radius+1):
            for b in range(y-radius, y+radius+1):
                if fuel(a, b, z):
                    yield a, b, z

    linked = set()
    pending = {(65, 56, 16)}
    while pending:
        x, y, z = pending.pop()
        linked.add((x, y, z))
        pending.update(square(x, y, z, 1))
        pending.update((x, y, h) for h in (z-1, z+1) if fuel(x, y, h))
        pending.difference_update(linked)
    columns = {(x, y) for x, y, _ in linked}
    across = {(a, b) for point in linked for a, b, _ in square(*point, 2)} - columns
    require(1 < len(columns) <= 100 and across, "Expected a linked stand with a narrow gap")
    lines = review.split(" | ")
    require(loc["Wildfire.Burn.Connected"].format(len(columns)-1) in lines and
            loc["Wildfire.Burn.Gap"].format(len(across)) in lines, "Wrong linked or exposed tile count")
    print("Other linked tiles", len(columns)-1, "across a narrow gap", len(across))


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    mode = (folder/"warden-shift").read_text()
    require(mode in ("watch", "day", "night"), "Unknown trial")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    with (folder/"probe"/"Localizations"/"enUS.csv").open() as file:
        loc = {r[0]: r[1] for r in csv.reader(file) if len(r) >= 2}
    rows = re.findall(r"^SHIFT hours=(\w+) status=(.+?) review=(.*)$", log, re.M)
    require([r[0] for r in rows] == (["True"] if mode == "day" else ["True", "False"]), "Missing shift evidence")
    for hours, status, review in rows:
        night = hours == "False"
        require(status == loc["Wildfire.Warden.OffDuty" if night else "Wildfire.Warden.Ready"], "Wrong duty")
        require(loc["Wildfire.Burn.Sites"].format(1, 0) in review and
                (loc["Wildfire.Burn.Unstaffed"].format(1) in review) == night, "Wrong staffed coverage")

    opening = Reading(folder/"opening.timber", 128)
    require(opening.day == 216 and opening.time % 768 == 459 and opening.tick == 797, "Unexpected opening")
    assignment = crew(world(opening.path))
    before = opening
    if mode != "day":
        before = Reading(folder/"after-shift.timber", 128)
        require(512 <= before.time % 768 <= 515 and assignment == crew(world(before.path)), "Different shift or staff")
    if "Wildfire.Burn.Gap" in loc:
        check_break(opening, rows[0][2], loc)
        if mode != "day":
            check_break(before, rows[1][2], loc)
    end = Reading(folder/("after-cancel.timber" if mode == "watch" else "after-fire.timber"), 128)
    check_elapsed(opening, end, observed_steps(folder, log))
    steps = decode((folder/"cooling.bin").read_bytes())
    require(list(steps) == list(range(opening.tick+1, end.tick+1)) and steps[end.tick] == projection(end),
            "Missing observations or disagreement with final save")
    if mode == "watch":
        a, b = world(before.path), world(end.path)
        require(a["Entities"] == b["Entities"] and all(a["Singletons"][key] == b["Singletons"][key]
                for key in ("DayNightCycle", "WildfireRuntime")), "Cancelling the review changed the world")
        print("Same Warden and five water. Coverage warning changed at shift end. Cancel preserved the world.")
        return

    # Validate the chosen oak independently of the panel or executor log.
    root = 65 + 128*(56 + 128*16)
    require(before.cells[root] == 0x110f and steps[before.tick+1][root][0] >> 13, "Expected the dry oak to catch")
    # Older player kits only showed the generic fire message.
    if "Wildfire.FireAlert.Warden" in loc:
        key = "Wildfire.FireAlert.Warden" if mode == "day" else "Wildfire.FireAlert.Unstaffed"
        warning = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
                   and f" tick={before.tick+1} " in line and " notification_sent=true " in line]
        require(len(warning) == 1 and f" focus_cell_index={root} " in warning[0] and
                f'message="{loc[key]}"' in warning[0], "Wrong watch or location in the ignition warning")
    if "Wildfire.ShowFire.One" in loc:
        focus = re.findall(r"^SHIFT_FOCUS age=(\d+) target=\(([^)]+)\) label=(.+)$", log, re.M)
        require(len(focus) == 1, "Missing live fire button")
        age, position, label = focus[0]
        point = tuple(float(axis) for axis in position.split(","))
        require(label == loc["Wildfire.ShowFire.One"] and point == (65.5, 16, 56.5) and
                steps[before.tick+int(age)][root][0] >> 13, "Fire button missed the burning oak")
        require(re.findall(r"^SHIFT_END visible=(\w+)$", log, re.M) == [str(mode == "night")],
                "Unexpected visibility after response")
    phases = re.findall(r"^SHIFT_RUN age=(\d+) hours=(\w+) phase=(\w+)$", log, re.M)
    sprays = re.findall(r'^wildfire_warden .* phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    if mode == "day":
        require(phases and phases[0] == ("0", "True", "Idle") and
                any(hours == "True" and phase == "AwaitingApplication" for _, hours, phase in phases) and
                sprays == [str(root)], "Expected one daytime spray on the reviewed oak")
    else:
        require(phases == [("0", "False", "Idle")] and not sprays, "Unexpected overnight dispatch")
    history = [summarize(row)["fire"] for tick, row in steps.items() if tick > before.tick]
    require(len(history) >= 60 and any(history), "Did not follow the fire")
    print(mode, "sprays", len(sprays), "peak flames", max(history), "after", len(history), "steps", history[-1],
          "oak fuel left", end.cells[root] & 15)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
