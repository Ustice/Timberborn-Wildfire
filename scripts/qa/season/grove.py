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
from ironfire import LATE, SEED, audit_day


# Two independently verified day 216 starts. The latter imports the flags'
# log stock as storage. Each has its own untouched native wind draw.
STOCK_DAWN = "2fe31b5818e5a6494e90dab6577e3b26a3dcc27d91bbb2d56dc40ccd407f2c9e"
SITES = (269119, 269120, 269121, 269248, 269249)


def timing(folder):
    slow = (folder / "season-clock").exists()
    require(slow == (folder / "settlement-drying").exists(), "Expected matched drying")
    return 1 if slow else 3


def taint_oaks(data):
    """Change just the imported soil contamination of five oaks in this private copy."""
    line = json.loads(data)["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1]
    key, encoded = line.split("\t")
    count = 128 * 128 * 33
    raw = bytearray(base64.b64decode(encoded, validate=True))
    require(key == "OWNED" and struct.unpack_from("<7I", raw) == (4, 1, 128, 128, 33, 522, SEED),
            "Unexpected grove snapshot")
    require(data.count(encoded.encode()) == 1 and struct.unpack_from("<I", raw, 108 + 6*count)[0] == count,
            "Ambiguous field")
    for root in SITES:
        for layer in range(3):
            index = root + layer * 128 * 128
            offset = 112 + 6*count + 4*index
            word, = struct.unpack_from("<I", raw, offset)
            require(word == 0x500c04, "Expected a clean oak")
            struct.pack_into("<I", raw, offset, word | (7 << 25))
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
    return taint_oaks(advanced) if (folder / "tainted-oaks").exists() else advanced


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
    require(not goods or len(goods) == 1 and goods[0]["Good"] == "Water", "Unexpected stock")
    return goods[0]["Amount"] if goods else 0


def audit_burns(folder, source, orders):
    check_archive(folder)
    require(digest(source) in (LATE, STOCK_DAWN), "Wrong dawn")
    rate = timing(folder)
    start = 174 * rate
    hit = 199 * rate
    copy = folder / "copy" / (folder.name + ".timber")
    verify_advanced(source, copy, lambda data: transform(data, rate, folder))
    log, frames = audit_day(folder, source, 216, rate, start, hit)
    plans = re.findall(r"^GROVE tick=(\d+) sites=(\S+) exposed=(\d+) downwind=(\d+) overhead=(\d+)$", log, re.M)
    require([(int(t)+1, tuple(map(int, cells.split(",")))) for t, cells, *_ in plans] == orders, "Wrong burn plan")
    require(not any(v[0] for t, v in frames.items() if t < hit) and "wildfire_natural_ignition_result" not in log,
            "Fire outside the planned burn")
    ages = (0, 10, 40, 100) if rate == 1 else (0, 10, 40, 100, 200, 350)
    files = {folder / f"fire-{hit+age}.timber" for age in ages}
    files.update(folder / f"fire-{t}.timber" for t, _ in orders)
    require(set(folder.glob("fire-*.timber")) == files, "Missing checkpoints")
    original = wind(source) | {"NextWindChangeTime": 217.25}
    if (folder / "reverse-wind").exists():
        original["WindDirection"] = {axis: -v for axis, v in original["WindDirection"].items()}
    require(all(wind(f) == original for f in (folder/"opening.timber", *files, folder/"end.timber")), "Wind changed")
    first = folder / f"fire-{hit}.timber"
    opening = Reading(first, 128)
    require(tuple(i for i, cell in enumerate(opening.cells) if cell >> 13) == orders[0][1], "Unexpected first flames")
    sprays = [int(t) - hit for t in re.findall(r"^WARDEN tick=(\d+) .*? reason=Applied ", log, re.M)]
    receipts = re.findall(r'^wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    require(len(sprays) == len(receipts), "Missed a spray")
    print("Plans", plans, "sprays (age, cell)", list(zip(sprays, receipts)))
    return log, frames, list(zip(sprays, map(int, receipts)))


def audit(folder, source):
    hit = 199 * timing(folder)
    log, frames, sprays = audit_burns(folder, source, [(hit, SITES)])
    first = folder / f"fire-{hit}.timber"
    if (folder / "district").exists():
        target = 5 if (folder / "reserve").exists() else 1
        require("access=(66, 64, 16)" in log and reserve(first, target) == target, "Station not ready")
        print("Reserve at ignition", target, "at dawn", reserve(folder / "end.timber", target))
    else:
        require(not sprays and "WARDEN tick=" not in log, "Unexpected worker")
    end = Reading(folder / "end.timber", 128)
    print("Sampled peak", max(f[0] for f in frames.values()), "last flame",
          max(t for t, f in frames.items() if f[0]) - hit, "remaining fuel", [end.cells[i] & 15 for i in SITES])
    return frames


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
