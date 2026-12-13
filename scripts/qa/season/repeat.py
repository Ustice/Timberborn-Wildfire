"""Two planned burns during the same drought workday, with one autonomous Warden."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, require
from ironfire import audit_day
from delivery import apply_frame
from grove import SITES, audit_burns, cargo, reserve, timing

FIRST, SECOND = 597, 637


def orders(second):
    return [(FIRST, SITES[3:]), (second, SITES[:3])]


def follow(folder, frames, sprays, second):
    # Join the entire live cell trace to the periodic saves. Each new order
    # should follow an extinguished first fire, not add to an existing one.
    saves = {int(f.stem[5:]): f for f in folder.glob("fire-*.timber")}
    cells = [0] * (128 * 128 * 33)
    states = {}
    with (folder / "fire-cells.bin").open("rb") as stream:
        for tick in frames:
            apply_frame(stream, cells, tick)
            if tick in saves:
                require(tuple(cells) == Reading(saves[tick], 128).cells, "Live field differs from save")
            states[tick] = {site: cells[site] for site in SITES}
        require(not stream.read(1), "Unexpected cells after dawn")
    require(all(t in frames for t in range(FIRST-1, FIRST+101)), "Incomplete response window")
    for t, sites in orders(second):
        require(frames[t-1][0] == 0, "Earlier fire was still burning")
        require(frames[t][0] == len(sites) and all(states[t][i] >> 13 for i in sites), "Wrong new flames")
    for age, cell in sprays:
        tick = FIRST + age
        require(cell in SITES and tick-1 in states and states[tick-1][cell] >> 13 and not states[tick][cell] >> 13,
                f"Check water application at {tick} against the target history")
    return states


def delivery(save):
    with zipfile.ZipFile(save) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    station, = [e["Id"] for e in entities if e["Template"] == "Wildfire.WardenStation.IronTeeth"]
    incoming = []
    for e in entities:
        c = e["Components"]
        job = c.get("GoodReserver", {})
        capacity = job.get("CapacityReservation", {})
        if capacity.get("Inventory") != station + ":Wildfire.WardenStation":
            continue
        amount = capacity["GoodAmount"]
        require(amount["Good"] == "Water" and amount["Amount"] > 0, "Unexpected delivery")
        incoming.append((e["Id"], c["Worker"]["Workplace"] == station, job))
    return incoming


def check_watch(save, expected, cells):
    reading = Reading(save, 128)
    require(all(reading.cells[i] == word for i, word in cells.items()), "Live oaks differ from save")
    require(reading.tick == expected and
            not any(word >> 13 for word in reading.cells), "Unexpected field while on watch")
    require(not delivery(save) and reserve(save, 5) == 3 and len(cargo(save)) == 1, "Warden not available")
    (station, _), = cargo(save).values()
    until = station["WatchUntilDay"]
    require(reading.time / 768 < until <= (reading.time + 33) / 768, "Unexpected watch deadline")


def audit(folder, source):
    mode = (folder / "repeat-grove").read_text()
    require(mode in ("40", "clear+13") and timing(folder) == 3, "Use the normal split trial")
    second_tick = SECOND
    if mode == "clear+13":
        clear = re.findall(r"^INCIDENT tick=(\d+) flames=0 ", (folder / "game.log").read_text(), re.M)
        second_tick = next(int(t) for t in clear if int(t) > FIRST) + 13
    require(not any((folder / flag).exists() for flag in ("tainted-oaks", "reverse-wind", "pine-road")), "Unexpected fixture")
    log, frames, sprays = audit_burns(folder, source, orders(second_tick))
    target = int((folder / "reserve").read_text())
    require(target in (2, 5) and "access=(66, 64, 16)" in log and f"DISTRICT reserve={target} stock=0" in log,
            "Expected the field station with an empty initial reserve")
    first = folder / f"fire-{FIRST}.timber"
    second = folder / f"fire-{second_tick}.timber"
    end = folder / "end.timber"
    require(reserve(first, target) == target and Reading(first, 128).drought, "Station not ready in drought")
    states = follow(folder, frames, sprays, second_tick)
    if mode == "clear+13":
        check_watch(folder / "watch-ready.timber", second_tick-4, states[second_tick-4])
        require("panel=Watching for flare-ups before restocking." in log and not delivery(second) and
                reserve(second, target) == 3, "Watch did not preserve coverage")
        print("Watch confirmed. Second ignition", second_tick, "spray ages",
              [FIRST+age-second_tick for age, _ in sprays if FIRST+age >= second_tick])
    print("Stock at both ignitions and dawn", [reserve(f, target) for f in (first, second, end)])
    print("Reserved space at second ignition (assigned Warden, water)",
          [(own, job["CapacityReservation"]["GoodAmount"]["Amount"]) for _, own, job in delivery(second)])
    require(not delivery(end) and len(cargo(end)) == 1 and reserve(end, target) == target, "Unfinished return or refill")
    finish = Reading(end, 128)
    require(not any(word >> 13 for word in finish.cells), "Still burning at dawn")
    for t, sites in orders(second_tick):
        print("Ignition", t, "fuel at ignition", [states[t][s] & 15 for s in sites],
              "at dawn", [finish.cells[s] & 15 for s in sites])
    return target, frames, sprays


def compare(low, high, source):
    for path in ("probe/ComputeShaders/wildfire_compute_mac", "copy"):
        def asset(folder):
            return folder / path / (folder.name + ".timber") if path == "copy" else folder / path
        require(digest(asset(low)) == digest(asset(high)), "Changed input or shader")
    require(all((f / "repeat-grove").read_text() == "40" for f in (low, high)), "Use the fixed schedule")
    a, b = [audit(folder, source) for folder in (low, high)]
    require((a[0], b[0]) == (2, 5), "Compare two then five")
    for t in (FIRST, SECOND):
        x, y = [Reading(folder / f"fire-{t}.timber", 128) for folder in (low, high)]
        print("At", t, "differing packed cells", sum(i != j for i, j in zip(x.cells, y.cells)),
              "air", sum(i != j for i, j in zip(x.air, y.air)))
    for target, frames, sprays in (a, b):
        clear = next(t for t in frames if t > SECOND and not frames[t][0])
        print("Target", target, "second fire, first clear sample", clear - SECOND, "spray ages",
              [FIRST+age-SECOND for age, _ in sprays if FIRST+age >= SECOND])


def parent(previous):
    check_archive(previous)
    require((previous / "repeat-grove").read_text() == "40" and timing(previous) == 3 and
            "SEASON finished day=217" in (previous / "game.log").read_text(), "Incomplete paired trial")
    source = previous / f"fire-{SECOND}.timber"
    current = Reading(source, 128)
    require(current.tick == SECOND and current.time == 216 * 768 + 192 and
            tuple(i for i, word in enumerate(current.cells) if word >> 13) == SITES[:3], "Unexpected second ignition")
    require(reserve(source, 2) == 0 and len(cargo(source)) == 1, "Expected an empty two-charge station")
    (_, assigned, job), = delivery(source)
    require(assigned and all(job[k]["GoodAmount"] == {"Good": "Water", "Amount": 2}
                             for k in ("StockReservation", "CapacityReservation")), "Expected Warden on refill trip")
    return source


def reload_trial(folder, previous):
    check_archive(folder)
    source = parent(previous)
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Changed copy")
    bundle = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(folder / bundle) == digest(previous / bundle), "Changed shader")
    opening = folder / "opening.timber"
    require(delivery(opening) == delivery(source) and cargo(opening) == cargo(source), "Changed water reservations")
    log, frames = audit_day(folder, source, 216, 3, SECOND, SECOND)
    require("GROVE tick=" not in log and "wildfire_natural_ignition_result" not in log, "Unexpected new ignition")
    require("STATION_WATER tick=637 label=Station water: 0/20  ·  Incoming: 2" in log and re.search(
        r"^WARDEN tick=637 staff=1 stock=0 fetching=True .*panel=Fire in range. The Warden is fetching water[.]$",
        log, re.M), "Station did not explain the saved delivery")
    require((folder / "delivery.png").is_file(), "No visible panel capture")
    targets = re.findall(r'^wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    require(tuple(sorted(map(int, targets))) == SITES[:3], "Expected one spray on each of the last three trees")
    dawn = folder / "end.timber"
    require(reserve(dawn, 2) == 2 and not delivery(dawn) and len(cargo(dawn)) == 1, "Incomplete refill")
    finish, baseline = (Reading(f / "end.timber", 128) for f in (folder, previous))
    require(not any(word >> 13 for word in finish.cells), "Fire remained at dawn")
    print("Delivery preserved. Three sprays. Last sampled flame", max(t for t, v in frames.items() if v[0]))
    print("At dawn, differing cells", sum(x != y for x, y in zip(finish.cells, baseline.cells)),
          "transport", sum(x != y for x, y in zip(finish.air, baseline.air)), "water", finish.water, baseline.water)


if __name__ == "__main__":
    {"audit": audit, "compare": compare, "parent": parent, "reload": reload_trial}[sys.argv[1]](*map(Path, sys.argv[2:]))
