"""Follow a single industrial spark through the next dawn in a working district."""
from pathlib import Path
import csv
import re
import sys

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection, summarize
from factory import read_world
from midgame import SOURCE
from warehouse_bell import audit_bell, BELL_MODES
from warehouse_gate import audit_gate, GATE_MODES

FACTORY = 34 + 128 * (24 + 128 * 9)
PAPER = 92 + 128 * (73 + 128 * 5)
PLAYER_TEXT = Path(__file__).resolve().parents[3] / "src/Wildfire.Timberborn/Data/Localizations/enUS.csv"


def building_warnings(log, origin, mode="day", locale=PLAYER_TEXT):
    # An archived notification uses the wording of its own player package.
    with locale.open() as file:
        messages = {row[0]: row[1] for row in csv.reader(file) if len(row) >= 2}
    sent = []
    for line in log.splitlines():
        if not line.startswith("wildfire_timberborn_player_fire_alert_updated ") or "notification_sent=true" not in line:
            continue
        row = dict(re.findall(r"(\w+)=(\S+)", line))
        if "structureonfire" not in row["classes"].split(","):
            continue
        tick, cell = int(row["tick"]), int(row["focus_cell_index"])
        x, y = cell % 128, cell // 128 % 128
        require(not any(tick - t < 30 and abs(x - px) <= 12 and abs(y - py) <= 12
                        for t, px, py in sent), "Repeated building alert in the same district")
        if not sent:
            coverage = "Outside"
            if mode == "paper-isolated":
                coverage = "Disconnected"
            elif mode in BELL_MODES:
                coverage = "AwaitingKeeper" if "Wildfire.BuildingFire.AwaitingKeeper" in messages else "Unstaffed"
            expected = messages["Wildfire.BuildingFire." + coverage]
            require(tick == 1 and cell == origin and f'message="{expected}"' in line,
                    "Opening warning lost the building or its coverage")
        sent.append((tick, x, y))
    require(sent, "No building warning at ignition")
    return len(sent)


def audit(folder, source):
    check_archive(folder)
    mode = (folder / "factory-day").read_text()
    bell = mode in BELL_MODES
    gate = mode in GATE_MODES
    paper = mode in ("paper", "paper-held") or bell or gate
    origin = PAPER if paper else FACTORY
    require((paper or mode in ("day", "day-held")) and digest(source) == digest(folder/"copy"/(folder.name+".timber")),
            "Unexpected settlement")
    if not bell and not gate and not mode.endswith("-held"):
        require(digest(source) == SOURCE, "Unrecognized day 452 source")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=453" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    start, end = [Reading(folder/name, 128) for name in ("opening.timber", "end.timber")]
    require(start.time == 452*768+351 and start.tick == 0 and not projection(start)
            and end.time == 453*768 and start.seed == end.seed != 0, "Wrong colony clock or active opening")
    print("Building warnings", building_warnings(log, origin, mode, folder / "probe/Localizations/enUS.csv"))
    initial = read_world(start.path)
    wind = initial["Singletons"]["WindService"]
    forecast = 453.25 if gate or bell or mode == "paper-held" else 452.5132
    if mode == "day-held":
        forecast = 452.75
    require(wind["NextWindChangeTime"] == forecast, "Unexpected forecast")
    observed = observed_steps(folder, log)
    check_elapsed(start, end, observed)
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [tick for _, tick in observed] and fields[end.tick] == projection(end),
            "Fire observations do not cover all dispatches through dawn")
    require(fields[1].get(origin, (0,))[0] >> 13, "Ignition missing at selected building")
    final = read_world(end.path)
    if bell:
        audit_bell(folder, log, mode, start, end, final)
    survivors = {e["Id"] for e in final["Entities"]}
    if paper:
        warehouse, = (e for e in initial["Entities"] if e["Template"] == "LargeWarehouse.Folktails"
                      and e["Components"]["BlockObject"]["Coordinates"] == {"X": 92, "Y": 73, "Z": 5})
        stock = warehouse["Components"]["Inventory:Stockpile"]["Storage"]["Goods"]
        require(stock == [{"Good": "Paper", "Amount": 745}], "Wrong paper warehouse")
        print("Original warehouse standing", warehouse["Id"] in survivors)
    else:
        factories = {e["Id"] for e in initial["Entities"] if e["Template"] == "ExplosivesFactory.Folktails"}
        require(len(factories) == 3 and factories - survivors, "No loss of a native factory")
        print("Factories lost", len(factories - survivors))
    history = {tick: summarize(rows) for tick, rows in fields.items()}
    for key in ("fire", "flash", "heat", "smoke", "ash_tiles", "ash_units"):
        peak = max(history, key=lambda t: history[t][key])
        last = max((t for t, row in history.items() if row[key]), default=0)
        print(key, "peak", history[peak][key], "at", peak, "last", last, "at dawn", history[end.tick][key])
    if gate:
        audit_gate(folder, log, mode, start, initial, fields, final)
    # A quick water release can remove the first ash before dawn.
    if not gate or mode == "paper-closed":
        require(history[end.tick]["ash_tiles"] and max(row["fire"] for row in history.values()) > 1,
                "Expected spread and residual ash")
    # The warehouse and housing district can still be burning at midnight. Measure
    # that ongoing incident separately from the two-factory cooling check.
    clear = all(not any(row[key] for key in ("fire", "flash", "smoke", "heat"))
                for tick, row in history.items() if tick > end.tick - 60)
    if not paper:
        require(clear, "Factory district never cooled for 60 steps")
    print("Clear for 60 steps", clear)
    print("Dispatches", end.tick, "residents", start.beavers, end.beavers,
          "district images", len(list(folder.glob("district-*.png"))))
    return start, fields


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
