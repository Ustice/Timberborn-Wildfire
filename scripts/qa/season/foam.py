"""A single paid foam nozzle followed by the same worker's real water tank."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, require
from ironfire import applied_ticks, audit_day


def charges(path):
    with zipfile.ZipFile(path) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    primed = []
    stations = []
    for entity in entities:
        c = entity["Components"]
        if "Wildfire.WardenSprayer" in c:
            require(c["Wildfire.WardenSprayer"] == {"Primed": True}, "Bad nozzle")
            primed.append(entity["Id"])
        if entity["Template"] == "Wildfire.WardenStation.IronTeeth":
            goods = c.get("Inventory:Wildfire.WardenStation", {}).get("Storage", {}).get("Goods", [])
            stations.append(sum(g["Amount"] for g in goods if g["Good"] == "WildfireFoam"))
    foam, = stations
    return foam, primed


def active(path, primed):
    from grove import cargo, SITES
    state = cargo(path)
    actor, = [key for key, (_, stock) in state.items() if stock == [{"Good": "Water", "Amount": 1}]]
    trip = state[actor][0]
    require(len(state) == 2 and trip["Phase"] in ((2, 3, 4) if primed else (2, 3, 4, 6))
            and trip["Cell"] in SITES, "Unexpected Warden trip")
    require(charges(path) == (0, [actor] if primed else []), "Wrong cartridge balance")
    return actor, trip["Cell"]


def receipts(log):
    return re.findall(r'^wildfire_warden beaver=(\S+) phase=(Returning|Retargeting) cell=(\d+) status="(Foam|Water) applied"$', log, re.M)


def check_trip(log, actor, first, remaining):
    sprays = receipts(log)
    require(len(sprays) == len(remaining) == len(list(applied_ticks(log))), "Wrong discharge count")
    require(sorted(int(s[2]) for s in sprays) == sorted(remaining), "Missed or repeated oak")
    require(all(s[0] == actor for s in sprays), "Worker changed")
    require(int(sprays[0][2]) == first, "First target changed")
    for n, (_, phase, _, kind) in enumerate(sprays):
        expected = ("Retargeting", "Foam") if n == 0 and len(remaining) == 5 else ("Returning", "Water")
        require((phase, kind) == expected, "Wrong spray or unexpected cartridge")
    if len(remaining) == 5:
        start = log.index('status="Foam applied"')
        between = log[start:log.index('status="Water applied"')]
        require("phase=Retargeting loaded=True reason=Applied" in between and
                "phase=AwaitingApplication loaded=True" in between and
                "phase=Fetching" not in between and "phase=Idle" not in between,
                "No second shot from the same tank")
    return [int(s[2]) for s in sprays]


def complete(folder):
    from grove import cargo, reserve
    end = folder / "end.timber"
    require(charges(end) == (0, []) and reserve(end, 5) == 5 and len(cargo(end)) == 1,
            "Unspent gear or incomplete refill")


def audit_fresh(folder, log):
    from grove import reserve, SITES
    require(charges(folder / "fire-597.timber") == (1, []) and log.count("FOAM supplied=1") == 1,
            "Expected a single cartridge")
    first, second = folder / "primed.timber", folder / "second.timber"
    actor, target = active(first, True)
    next_actor, next_target = active(second, False)
    require(actor == next_actor and reserve(first, 5) == reserve(second, 5) == 4, "Equipment changed")
    sites = check_trip(log, actor, target, SITES)
    require(sites[1] == next_target, "Follow-up target changed")
    before, after = Reading(first, 128), Reading(second, 128)
    require(before.cells[target] >> 13 and not after.cells[target] >> 13 and
            (after.cells[target] >> 10 & 3) > 0, "Foam did not wet and quench the first oak")
    bubbles, = re.findall(r"^FOAM bubbles=(\d+)$", log, re.M)
    require(int(bubbles) >= 6 and (folder / "foam.png").stat().st_size > 0, "Missing foam impact")
    complete(folder)
    return sites


def batch_stock(path):
    from collections import Counter
    with zipfile.ZipFile(path) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    machine, = [e["Components"] for e in entities if e["Template"] == "GreaseFactory.IronTeeth"]
    require(machine["Manufactory"]["CurrentRecipe"] == "WildfireFoam", "Wrong recipe")
    workshop = Counter({g["Good"]: g["Amount"] for g in
                        machine.get("Inventory:Manufactory", {}).get("Storage", {}).get("Goods", [])})
    total = Counter()
    for e in entities:
        for name, part in e["Components"].items():
            if name.startswith("Inventory:"):
                for good in part.get("Storage", {}).get("Goods", []):
                    total[good["Good"]] += good["Amount"]
        held = e["Components"].get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if held:
            total[held["Good"]] += held["Amount"]
    return workshop, total


def audit_batch(folder, log, hit):
    from delivery import apply_frame
    require("FOAM supplied=" not in log and log.count("FOAM ash=10") == 1, "Unexpected starter goods")
    received, total = batch_stock(folder / "received.timber")
    require(total["ContaminatedAsh"] == received["ContaminatedAsh"] == 10 and
            total["WildfireFoam"] == 0, "Missing delivery to Grease Factory")
    made, total = batch_stock(folder / "separated.timber")
    require(total["WildfireFoam"] == made["WildfireFoam"] == 4 and total["ContaminatedAsh"] == 0 and
            made["Badwater"] == 1, "Incorrect production")
    require(charges(folder / "stocked.timber")[0] > 0, "No foam delivered")
    at_burn = folder / f"fire-{hit}.timber"
    require(charges(at_burn) == (4, []), "Incomplete station reserve")
    shots = receipts(log)
    # Additional targets, including reignited cells, can be legitimate.
    # Require each discharge to strike current flame and leave a wet cell.
    kinds = [s[3] for s in shots]
    require(kinds[:8] == ["Foam", "Water"] * 4 and "Foam" not in kinds[8:], "Wrong cartridge use")
    require(all(shots[i][0] == shots[i+1][0] for i in range(0, 8, 2)), "Warden changed mid-tank")
    sites = [int(s[2]) for s in shots]
    steps = dict(zip(applied_ticks(log), sites))
    require(len(steps) == len(sites), "Unobserved discharge")
    cells = [0] * (128*128*33)
    with (folder / "fire-cells.bin").open("rb") as trace:
        for t in map(int, re.findall(r"^INCIDENT tick=(\d+) ", log, re.M)):
            if t in steps:
                require(cells[steps[t]] >> 13, "No flame before spray")
            apply_frame(trace, cells, t)
            if t in steps:
                cell = cells[steps.pop(t)]
                require(not cell >> 13 and (cell >> 10 & 3), "No wet impact")
    require(not steps, "Missing spray frame")
    _, final = batch_stock(folder / "end.timber")
    require(charges(folder / "end.timber") == (0, []) and final["WildfireFoam"] == 0 and
            final["ContaminatedAsh"] == 0, "Incorrect cartridge balance at dawn")
    print("One batch, four foam applications and", len(sites)-4, "water applications")
    return sites


def parent(previous):
    check_archive(previous)
    require((previous / "warden-foam").read_text() == "1", "Wrong trial")
    audit_fresh(previous, (previous / "game.log").read_text())


def reload(folder, previous):
    from grove import cargo, SITES
    check_archive(folder)
    stage = (folder / "foam-reload").read_text()
    require(stage in ("primed", "second"), "Wrong checkpoint")
    source = previous / (stage + ".timber")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Input changed")
    opening = folder / "opening.timber"
    before, after = Reading(source, 128), Reading(opening, 128)
    require(before.time - after.time in (0, 1) and (before.tick, before.phase, before.cells, before.air,
            before.water, before.beavers) == (after.tick, after.phase, after.cells, after.air,
            after.water, after.beavers), "State changed on reload")
    actor, target = active(source, stage == "primed")
    require(cargo(source) == cargo(opening) and charges(source) == charges(opening), "Load changed gear or station")
    log, frames = audit_day(folder, opening, 216, 3, after.tick, after.tick)
    require("FOAM supplied" not in log and "GROVE tick=" not in log and not frames[max(frames)][0],
            "Repeated preparation or unfinished burn")
    remaining = [i for i in SITES if before.cells[i] >> 13]
    require(len(remaining) == (5 if stage == "primed" else 4), "Unexpected fires at load")
    print("Reloaded", stage, "native tick offset", after.time-before.time, "treated",
          check_trip(log, actor, target, remaining))
    complete(folder)


if __name__ == "__main__":
    if sys.argv[1] == "tick":
        print(Reading(Path(sys.argv[2]), 128).tick)
    else:
        {"parent": parent, "reload": reload}[sys.argv[1]](*map(Path, sys.argv[2:]))
