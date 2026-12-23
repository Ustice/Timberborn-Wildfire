"""A native plan for five oaks in a working Iron Teeth settlement, with steady wind."""
import base64
import json
import re
import struct
import sys
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, require
from incident import advance_tick, verify_advanced, wind, write_advanced
from ironfire import applied_ticks, LATE, SEED, audit_day


# Two independently verified day 216 starts. The latter imports the flags'
# log stock as storage. Each has its own untouched native wind draw.
STOCK_DAWN = "2fe31b5818e5a6494e90dab6577e3b26a3dcc27d91bbb2d56dc40ccd407f2c9e"
SITES = (269119, 269120, 269121, 269248, 269249)


def timing(folder):
    slow = (folder / "season-clock").exists()
    require(slow == (folder / "settlement-drying").exists(), "Expected matched drying")
    return 1 if slow else 3


def taint_oaks(data, mode):
    """Only the three fuel layers of each of the five test oaks may change."""
    require(mode in ("5", "fuel"), "Unexpected tainted oak fixture")
    line = json.loads(data)["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1]
    key, encoded = line.split("\t")
    count = 128 * 128 * 33
    raw = bytearray(base64.b64decode(encoded, validate=True))
    require(key == "OWNED" and struct.unpack_from("<7I", raw) == (4, 1, 128, 128, 33, 522, SEED),
            "Unexpected grove snapshot")
    require(data.count(encoded.encode()) == 1 and struct.unpack_from("<I", raw, 108 + 6*count)[0] == count,
            "Ambiguous field")
    # The historical fixture ("5") set soil grade seven. The native
    # soil sweep can clear it before the fire. Mark the fuel itself
    # as TaintedSource (2) instead of TaintIfSourceContaminated (1).
    for root in SITES:
        for layer in range(3):
            index = root + layer * 128 * 128
            offset = 112 + 6*count + 4*index
            word, = struct.unpack_from("<I", raw, offset)
            require(word == 0x500c04, "Expected a clean oak")
            changed = word | (7 << 25) if mode == "5" else (word & ~(7 << 22)) | (2 << 22)
            struct.pack_into("<I", raw, offset, changed)
    return data.replace(encoded.encode(), base64.b64encode(raw))


def transform(data, rate, folder):
    weather = json.loads(data)["Singletons"]["WindService"]
    draw = str(weather["NextWindChangeTime"]).encode()
    old = b'"NextWindChangeTime":' + draw
    require(data.count(old) == 1, "Unexpected next wind draw")
    delayed = data.replace(old, b'"NextWindChangeTime":217.25')
    if (folder / "reverse-wind").exists():
        direction = weather["WindDirection"]
        def heading(sign):
            values = {axis: sign * value for axis, value in direction.items()}
            return b'"WindDirection":' + json.dumps(values, separators=(",", ":")).encode()
        require(delayed.count(heading(1)) == 1 and (folder / "tainted-oaks").exists(), "Unexpected wind trial")
        delayed = delayed.replace(heading(1), heading(-1))
    advanced = advance_tick(delayed, 128, 174, SEED, 174 * rate)
    taint = folder / "tainted-oaks"
    return taint_oaks(advanced, taint.read_text()) if taint.exists() else advanced


def prepare(source, dest):
    require(digest(source) in (LATE, STOCK_DAWN), "Expected the pinned day 216 dawn")
    folder = dest.parent.parent
    rate = timing(folder)
    write_advanced(source, dest, lambda data: transform(data, rate, folder))
    verify_advanced(source, dest, lambda data: transform(data, rate, folder))
    (folder / "hold-wind").write_text("217.25")
    (folder / "incident").write_text(str(174 * rate))
    (folder / "grove-burn").write_text("five oaks")


def reserve(save, target):
    with zipfile.ZipFile(save) as archive:
        world = json.loads(archive.read("world.json"))
    building, = [e for e in world["Entities"] if e["Template"] == "Wildfire.WardenStation.IronTeeth"]
    c = building["Components"]
    require(c.get("Wildfire.WardenStation", {}).get("ReserveTarget", 1) == target, "Wrong reserve target")
    # Empty dedicated inventories can be absent even with an inbound reservation.
    goods = c.get("Inventory:Wildfire.WardenStation", {}).get("Storage", {}).get("Goods", [])
    if (save.parent / "warden-foam").exists():
        goods = [g for g in goods if g["Good"] != "WildfireFoam"]
    require(not goods or len(goods) == 1 and goods[0]["Good"] == "Water", "Unexpected stock")
    return goods[0]["Amount"] if goods else 0


def check_tainted_smoke(air, log, review):
    if review:
        previews = [line.split() for line in log.splitlines() if line.startswith("GROVE_REVIEW ")]
        require(len(previews) == 1 and "tainted=True" in previews[0], "Missing contaminated fuel warning")
    # Dense clean smoke can cause a toxic decision. Verify the actual
    # contamination channel on the first five emissions.
    require(all((air[i] >> 3 & 7) and (air[i] >> 6 & 7) for i in SITES),
            "Expected contaminated smoke from each test oak at ignition")


def audit_burns(folder, source, orders):
    check_archive(folder)
    require(digest(source) in (LATE, STOCK_DAWN), "Wrong dawn")
    rate = timing(folder)
    start = 174 * rate
    hit = orders[0][0]
    copy = folder / "copy" / (folder.name + ".timber")
    verify_advanced(source, copy, lambda data: transform(data, rate, folder))
    log, frames = audit_day(folder, source, 216, rate, start, hit)
    plans = re.findall(r"^GROVE tick=(\d+) sites=(\S+) exposed=(\d+) downwind=(\d+) overhead=(\d+)$", log, re.M)
    require([(int(t)+1, tuple(map(int, cells.split(",")))) for t, cells, *_ in plans] == orders, "Wrong burn plan")
    require(not any(v[0] for t, v in frames.items() if t < hit) and "wildfire_natural_ignition_result" not in log,
            "Fire outside the planned burn")
    ages = (0, 10, 40, 100) if rate == 1 else (0, 10, 40, 100, 200, 350)
    if (folder / "foam-batch").exists():
        ages = (0, 10, 40, 100, 200)
    files = {folder / f"fire-{hit+age}.timber" for age in ages}
    require(set(folder.glob("fire-*.timber")) == files, "Missing checkpoints")
    original = wind(source) | {"NextWindChangeTime": 217.25}
    if (folder / "reverse-wind").exists():
        original["WindDirection"] = {axis: -v for axis, v in original["WindDirection"].items()}
    require(all(wind(f) == original for f in (folder/"opening.timber", *files, folder/"end.timber")), "Wind changed")
    first = folder / f"fire-{hit}.timber"
    opening = Reading(first, 128)
    require(tuple(i for i, cell in enumerate(opening.cells) if cell >> 13) == orders[0][1], "Unexpected first flames")
    if (folder / "tainted-oaks").exists():
        check_tainted_smoke(opening.air, log, (folder / "review-grove").exists())
    sprays = [t - hit for t in applied_ticks(log)]
    receipts = re.findall(r'^wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    if (folder / "foam-batch").exists():
        from foam import audit_batch, committed_ticks
        receipts = audit_batch(folder, log, hit)
        sprays = [t - hit for t in committed_ticks(log)]
    elif (folder / "warden-pair").exists():
        from primer import matched_plan
        plan = matched_plan(folder, log)
        sprays, receipts = zip(*plan)
    elif (folder / "warden-foam").exists():
        from foam import audit_fresh
        receipts = audit_fresh(folder, log)
    require(len(sprays) == len(receipts), "Missed a spray")
    print("Plans", plans, "sprays (age, cell)", list(zip(sprays, receipts)))
    return log, frames, list(zip(sprays, map(int, receipts)))


def audit(folder, source):
    hit = 704 if (folder / "foam-batch").exists() else 199 * timing(folder)
    log, frames, sprays = audit_burns(folder, source, [(hit, SITES)])
    if (folder / "fire-zoom").exists():
        require("FIRE_ZOOM complete" in log, "Zoom comparison incomplete")
    first = folder / f"fire-{hit}.timber"
    if (folder / "district").exists():
        target = 5 if (folder / "reserve").exists() else 1
        require("access=(66, 64, 16)" in log and reserve(first, target) == target, "Station not ready")
        print("Reserve at ignition", target, "at dawn", reserve(folder / "end.timber", target))
    else:
        require(not sprays and "WARDEN tick=" not in log, "Unexpected worker")
    if (folder / "warden-haze").exists():
        audit_warden_haze(log)
    end = Reading(folder / "end.timber", 128)
    print("Sampled peak", max(f[0] for f in frames.values()), "last flame",
          max(t for t, f in frames.items() if f[0]) - hit, "remaining fuel", [end.cells[i] & 15 for i in SITES])
    return frames


def audit_warden_haze(log):
    """Keep the complete first trip in Warden control, including the walk back."""
    trigger, = re.findall(r"^WARDEN_HAZE revision=(\d+) cell=(\d+) target=(\d+) ", log, re.M)
    revision, cell, target = map(int, trigger)
    require(cell // (128*128) == 17 and target in SITES, "Unexpected route or height")
    plans = [(int(r), kind, int(count)) for r, kind, count in
             re.findall(r"^WARDEN_PLAN (\d+) (\w+) (\d+) ", log, re.M)]
    require(len(plans) >= 3 and plans[0] == (revision, "direct", 1) and
            plans[1][:2] == (revision + 1, "bypass") and plans[2][1] == "bypass" and
            revision + 1 < plans[2][0] <= revision + 8 and all(1 < n <= 21 for _, _, n in plans[1:3]),
            "Expected a direct pickup route, one smoke detour and a return detour")
    _, trip = log.split("WARDEN_HAZE ", 1)
    trip, done, _ = trip.partition(f'phase=Idle cell={target} status="Response complete"')
    require(done and trip.count('status="Water applied"') == 1 and
            f'phase=Returning cell={target} status="Water applied"' in trip, "Wrong or repeated water delivery")
    rows = re.findall(r"^WARDEN tick=(\d+) staff=1 stock=(\d+) fetching=False phase=(\w+) loaded=(\w+)", trip, re.M)
    require("phase=Approaching loaded=True reason=None status=Responding panel=Taking a detour to the fire." in trip and
            "phase=Returning loaded=False reason=Applied status=Responding panel=Taking a detour back to the station." in trip,
            "Station panel did not reflect both detours")
    rows = [row for i, row in enumerate(rows) if not i or row[1:] != rows[i-1][1:]]
    require([r[1:] for r in rows] == [("4", "Approaching", "True"), ("4", "Applying", "True"),
            ("4", "AwaitingApplication", "True"), ("4", "Returning", "False")], "Unexpected water balance")
    require(plans[2][0] >= revision + int(rows[-1][0]) - int(rows[0][0]), "Second bend before discharge")
    path = [dict(pair.split("=", 1) for pair in line.split()[1:])
            for line in log.splitlines() if line.startswith("WARDEN_ROUTE ")]
    require([int(r["elapsed"]) for r in path] == list(range(97)) and path[0]["step"] == rows[0][0],
            "Incomplete trip observations")
    home = next((i for i, r in enumerate(path) if int(r["step"]) > int(rows[-1][0]) and
                 abs(float(r["x"])-66.5) < .25 and abs(float(r["y"])-64.5) < .25 and
                 abs(float(r["z"])-16) < .25), None)
    require(home is not None, "Did not reach station")
    require(all(r["job"] == "WardenExecutor" and r["before"] == r["after"] == "True" and
                r["flame"] == "0" and int(r["risk"]) in (0, 1) for r in path[:home+1]),
            "Unsafe segment or control released before reaching the station")
    print("Warden haze", cell, "plans", plans[:3], "delivered", target, "home after native ticks", home)


def cargo(file):
    """Only compare station and active Warden state. Other haulers continue working."""
    with zipfile.ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    state = {}
    for e in entities:
        c = e["Components"]
        if e["Template"] == "Wildfire.WardenStation.IronTeeth":
            state[e["Id"]] = (c["Wildfire.WardenStation"], c.get("Inventory:Wildfire.WardenStation", {}))
        equipment = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        if equipment or "Wildfire.WardenExecutor" in c:
            state[e["Id"]] = (c.get("Wildfire.WardenExecutor"), equipment)
    return state


def parent(previous):
    check_archive(previous)
    source = previous / "fire-209.timber"
    require(timing(previous) == 1 and (previous / "reserve").read_text() == "5", "Use the stocked slow trial")
    require("SEASON finished day=217" in (previous / "game.log").read_text(), "Incomplete parent")
    require(reserve(source, 5) == 3 and Reading(source, 128).tick == 209, "Not the loaded second trip")
    state = cargo(source)
    worker, = [trip for trip, goods in state.values() if goods == [{"Good": "Water", "Amount": 1}]]
    require(worker["Phase"] == 2 and worker["Cell"] in SITES and len(state) == 2, "Expected one loaded Warden")
    return source


def reload_trial(folder, previous):
    check_archive(folder)
    source = parent(previous)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different input")
    require(timing(folder) == 1 and (folder / "district").read_text() == "return", "Wrong clock or station")
    opening = folder / "opening.timber"
    before, after = Reading(source, 128), Reading(opening, 128)
    # Native DayNightCycle.Load reconstructs an integer from fractional progress.
    # This specific mid-day copy reopens at 174/768. Keep that discrepancy visible.
    require(before.time == 216 * 768 + 175 and after.time == 216 * 768 + 174, "Unexpected native day fraction")
    print("Native day update at save / reload", before.time % 768, after.time % 768)
    require((before.tick, before.phase, before.cells, before.air, before.water, before.beavers) ==
            (after.tick, after.phase, after.cells, after.air, after.water, after.beavers), "Changed state at reload")
    require(cargo(source) == cargo(opening), "Changed equipment, target, route or reserve")
    log, frames = audit_day(folder, opening, 216, 1, 209, 209)
    require("GROVE tick=" not in log and "wildfire_natural_ignition_result" not in log, "Repeated ignition")
    require({p.stem for p in folder.glob("fire-*.timber")} == {f"fire-{i}" for i in (209, 219, 249, 309)},
            "Missing reload checkpoints")
    require(all(wind(p) == wind(source) for p in folder.glob("*.timber")), "Wind changed")
    require(reserve(folder / "end.timber", 5) == 5 and len(cargo(folder / "end.timber")) == 1, "Incomplete refill")
    applied = [int(i) for i in re.findall(
        r'^wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"$', log, re.M)]
    remaining = [i for i in SITES if before.cells[i] >> 13]
    require(len(remaining) == 4 and sorted(applied) == remaining and frames[327][0] == 0, "Missed or repeated spray")
    print("Reloaded with three in reserve and one carried. Four distinct sprays, no remaining flames.")
    return log


if __name__ == "__main__":
    {"prepare": prepare, "audit": audit, "parent": parent, "reload": reload_trial}[sys.argv[1]](*map(Path, sys.argv[2:]))
