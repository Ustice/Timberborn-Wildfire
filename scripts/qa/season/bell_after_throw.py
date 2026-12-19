"""Reload the dry crossing with an empty walk, a delivery and a separate water return."""
from pathlib import Path
import re
import sys

from bell_backup import verify_water
from bell_dry_reload import check_work
from bell_resume import check_runner_limit, rejoin
from check import check_player, require
from district import duties, workplaces, world
from incident import PINE

START = PINE.hit + 40


def crew(file):
    entities = world(file)["Entities"]
    bell, keeper, workplaces_on_call = workplaces(entities)
    require(all(workplaces_on_call.values()) and not bell["Components"]["Wildfire.FireBell"]["AllowTankWater"],
            "Expected all workplaces participating and no tank backup")
    assignments = {}
    for entity in entities:
        c = entity["Components"]
        trip = c.get("Wildfire.BorrowedDutyExecutor", {})
        if not trip.get("Phase"):
            continue
        worker = entity["Id"].replace("-", "")
        goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        assignments[worker] = trip, c["Wildfire.BorrowedReturn"], goods, c["Worker"]["Workplace"]
    return bell["Id"], keeper, assignments


def roles(bell, assignments):
    found = {}
    for worker, (trip, binding, goods, employer) in assignments.items():
        require(not trip["Cancel"] and trip["WaterSortie"] != trip["ReturnOnly"], "Unexpected role")
        if trip["WaterSortie"]:
            require(trip["Donor"] == employer, "Volunteer changed workplace")
        require(bool(goods) == binding["Assigned"] and (not goods or goods == [{"Good": "Water", "Amount": 1}]),
                "Unexpected return binding or cargo")
        if not goods:
            require(trip["WaterSortie"] and trip["Phase"] == 3 and trip.get("ReturningBell") == bell,
                    "Empty walker lost the bell")
            role = "empty"
        elif trip["ReturnOnly"]:
            require(trip["Phase"] == 3 and trip["ReturnInventory"] == binding["Destination"],
                    "Lost the independent return destination")
            role = "deposit"
        else:
            require(trip["Phase"] == 6 and trip["Bell"] == bell, "Expected a delivery at the original bell")
            role = "delivery"
        require(role not in found, "Repeated opening role")
        found[role] = worker
    require(found.keys() == {"empty", "delivery", "deposit"}, "Incomplete crew at the checkpoint")
    return found


def check_opening(log, cells):
    early, marker, _ = log.partition(f"INCIDENT tick={START+1} ")
    panel = re.search(r"^BELL_PANEL age=(\d+) update=\d+ text=(.*)$", early, re.M)
    require(panel and panel[1] == "40" and "Fetching 0 · Delivering 1 · Returning 1" in panel[2],
            "Bell panel lost the walk home or counted the independent return")
    alerts = re.findall(r"^wildfire_restored_fire_alert tick=(\d+) cell=(\d+)$", log, re.M)
    require(len(alerts) == 1 and int(alerts[0][0]) == START, "Expected one warning for the loaded fire")
    cell = int(alerts[0][1])
    require(marker and f"wildfire_timberborn_player_fire_alert_focus_ready cell_index={cell}\n" in early and
            f"wildfire_restored_fire_alert tick={START} cell={cell}\n" in early and
            cell < len(cells) and cells[cell] >> 13, "Warning did not target an opening flame in time")


def check_calls(rows, workers):
    empty, delivery, deposit = (workers[name] for name in ("empty", "delivery", "deposit"))
    opening = {r[1]: r[2:6] for r in rows if int(r[0]) == START}
    require(opening == {empty: ("Returning", "False", "True", "False"),
                        delivery: ("ApproachingFire", "True", "True", "True"),
                        deposit: ("Returning", "True", "True", "True")},
            "New or missing volunteer at the opening")
    # Only the empty walker and the delivery occupy slots. While both
    # are still on duty exactly one further worker can join this crew.
    home = next((int(t) for t, who, phase, *_ in rows if who == empty and phase == "Idle"), None)
    spent = next((row for row in rows if row[1] == delivery and row[3] == "False"), None)
    require(home and spent and spent[6] != "-" and int(spent[0]) < home,
            "Missing saved delivery during the walk home")
    calls = [(int(t), who) for t, who, phase, *_ in rows if phase == "FetchingWater"]
    early = [who for t, who in calls if t < home]
    require(len(early) == 1 and early[0] not in opening, "Expected only one replacement before the empty return ended")
    require(any(who == empty and t > home for t, who in calls), "The empty walker never volunteered again")
    print("First replacement at", calls[0][0]-PINE.hit, "empty walk ended at", home-PINE.hit)


def audit(folder, source):
    require((source.parent/"bell-backup").read_text() == "dry-off" and
            (folder/"bell-backup").read_text() == "resume-dry", "Wrong crossing")
    require(check_player(source.parent) == check_player(folder), "Changed player package")
    _, opening, end, log = rejoin(folder, source, start=START)
    bell, keeper, assignments = crew(source)
    require(crew(opening.path) == (bell, keeper, assignments), "Changed crew or return destination")
    workers = roles(bell, assignments)
    parent = duties((source.parent/"game.log").read_text())
    require(any(int(r[0]) == START and r[1] == workers["empty"] and r[6] != "-" for r in parent),
            "Missing pre-save throw")
    check_opening(log, opening.cells)
    rows = duties(log)
    check_runner_limit(rows)
    check_calls(rows, workers)
    saved = {workers["delivery"], workers["deposit"]}
    checkpoints = [f"fire-{START+n}.timber" for n in (0, 10, 40, 100, 200, 350)] + ["end.timber"]
    flow = verify_water(folder, source, "resume-dry", checkpoints, saved_shore=saved)
    require(flow.opening == saved and not flow.carried and not crew(end.path)[2], "Outstanding duty or bucket")
    returning = workers["deposit"]
    production = re.findall(r"^BELL_PRODUCING tick=(\d+) actor=([0-9a-f]{32}) employer=([0-9a-f]{32})$", log, re.M)
    check_work(rows, {returning: assignments[returning][3].replace("-", "")},
               [entry for entry in production if entry[1] == returning], opening_phase="Returning")
    print("Saved", len(saved), "new fills", len(flow.pickups), "throws", sum(flow.throws.values()),
          "deposits", sum(flow.deposits.values()))


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
