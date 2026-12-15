"""Follow ash from a tainted oak burn into the original Iron Teeth gathering flag."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, digest, require
from deck import at, world
from plume import native_fields

CLEAN, TAINTED = "FertileAsh", "ContaminatedAsh"
JOB = "Wildfire.AshHarvestExecutor"
BIN = "Inventory:Wildfire.FertileAshOutput"
UNIT = {"Good": TAINTED, "Amount": 1}


def bins(entities):
    flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)
    return flag["Id"], flag["Components"].get(BIN, {}).get("Storage", {}).get("Goods", [])


def deposits(file):
    reading = Reading(file, 128)
    require(not any(cell & 0xe0f0 for cell in reading.cells), "Expected a cooled stand")
    return {i: (word >> 9 & 7, word >> 12 & 7) for i, word in enumerate(reading.air) if word & 0x7e00}


def carried(entities, flag):
    worker, = [e for e in entities.values() if JOB in e["Components"]]
    row = worker["Components"]
    order = row[JOB]
    require(order["Phase"] == 4 and order["Workplace"] == flag and 1 <= order["AshContamination"] <= 7,
            "Wrong harvest or grade")
    require(row["GoodCarrier"]["CarriedGood"]["GoodAmount"] == UNIT, "Wrong carried good")
    seat = row["GoodReserver"]["CapacityReservation"]
    require(seat["Inventory"] == flag + ":Wildfire.FertileAshOutput" and seat["GoodAmount"] == UNIT,
            "Wrong reserved good or destination")
    return worker["Id"], order["Cell"], order["AshContamination"]


def reconcile(before, after, contaminated, log):
    """Charge each loss once to a real collection or native water transaction."""
    remaining = before.copy()
    picked = clean = tainted = 0
    dose = 0.
    for line in log.splitlines():
        if not line.startswith(("wildfire_ash_pickup ", "wildfire_ash_washout ")):
            continue
        event, *fields = line.split()
        data = dict(field.split("=", 1) for field in fields)
        index, units, grade = (int(data[k]) for k in ("cell", "units", "band"))
        quantity, band = remaining.get(index, (0, 0))
        require(0 < units <= quantity and grade == band, "Invalid ash debit")
        if event == "wildfire_ash_pickup":
            require(units == 1 and bool(band) == contaminated, "Gatherer removed the wrong grade or quantity")
            picked += units
        else:
            volume = float(data["volume"])
            # A shallow or already contaminated water column can saturate before the full dose.
            require(0 <= volume <= .02 * units + 1e-6 and (band or not volume), "Unexpected water dose")
            dose += volume
            if band:
                tainted += units
            else:
                clean += units
        if quantity > units:
            remaining[index] = quantity - units, grade
        else:
            del remaining[index]
    require(remaining == after, "Receipts do not explain the saved ash field")
    return picked, clean, tainted, dose


def balance(file, before, contaminated, log, existing):
    good = TAINTED if contaminated else CLEAN
    removed, clean, tainted, dose = reconcile(before, deposits(file), contaminated, log)
    print("Washed away", clean, "clean", tainted, "contaminated · native taint volume", round(dose, 6))
    _, entities = world(file)
    held = 0
    for entity in entities.values():
        row = entity["Components"]
        if JOB in row and row[JOB]["Phase"] in (4, 5):
            require(row["GoodCarrier"]["CarriedGood"]["GoodAmount"] == {"Good": good, "Amount": 1},
                    "Unexpected dawn cargo")
            held += 1
    stock = bins(entities)[1]
    stored = sum(item["Amount"] for item in stock)
    require(all(item["Good"] == good for item in stock) and existing + removed == stored + held, "Unaccounted ash")
    print("Dawn balance", good, "opening stock", existing, "picked up", removed, "stored", stored, "carried", held)


def check_range(folder, flag, observed, before, existing):
    require("reason=no_contaminated_ash_target" in observed and "reason=no_ash_capacity" not in observed,
            "Expected range to limit collection before capacity")
    def outside(index):
        x, y, z = index % 128, index // 128 % 128, index // 16384
        return (x - 59)**2 + (y - 65)**2 + (z - 16)**2 > 16**2

    expected = {i: item for i, item in before.items() if outside(i)}
    stock = existing + sum(n for i, (n, _) in before.items() if not outside(i))
    require(expected and existing < stock < 20, "Expected a partly reachable field and spare capacity")
    for file in (folder/"idle.timber", folder/"end.timber"):
        require(deposits(file) == expected, "Expected only deposits beyond the flag radius")
        _, rows = world(file)
        require(bins(rows) == (flag, [{"Good": TAINTED, "Amount": stock}]), "Wrong flag stock")
        for e in rows.values():
            row = e["Components"]
            require(JOB not in row and TAINTED not in str(row.get("GoodReserver")), "Outstanding ash reservation")
    print("Idle at", Reading(folder/"idle.timber", 128).tick, "sites beyond 16 tiles", len(expected))


def day(folder, source, before, log, *, existing=0, control=False):
    filling = existing > 0
    start_day, tick = (218, 1443) if filling else (217, 982)
    observed, marker, _ = log.partition(f"SEASON finished day={start_day + 1}")
    require(marker and any(grade for _, grade in before.values()) and all(n for n, _ in before.values()),
            "Expected a contaminated grove at dawn")
    if not filling:
        require(any(not grade for _, grade in before.values()), "Missing clean comparison deposit")
    ticks = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched .*?tick=(\d+) ", observed, re.M)]
    first, end = Reading(source, 128), Reading(folder/"end.timber", 128)
    require((first.time, first.tick, end.time, end.tick) == (start_day*768, tick, (start_day+1)*768, tick+461)
            and ticks == list(range(tick+1, tick+462)), "Unexpected day or missing dispatch")
    print("Opening ash", sum(n for n, _ in before.values()), "deposits", len(before))
    balance(folder/"end.timber", before, not control, observed, existing)
    return observed


def audit(folder, source):
    check_archive(folder)
    require(digest(folder/"copy"/(folder.name+".timber")) == digest(source), "Changed input")
    mode = (folder/"collect-ash").read_text()
    returning = mode == "cleanup-return"
    control = mode == "cleanup-control"
    filling = mode == "cleanup-range"
    require(control or returning or filling or mode == "cleanup", "Wrong cleanup trial")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Native failure")
    require("ASH priority=" + (CLEAN if control else TAINTED) in log, "Wrong priority")
    initial, original = world(source)
    opening, start = world(folder/"opening.timber")
    flag, goods = bins(start)
    require(initial == opening and bins(original) == (flag, goods), "Opening state changed")
    before = deposits(source)
    if filling:
        item, = goods
        require(item["Good"] == TAINTED and 0 < item["Amount"] < 20, "Missing prior cleanup")
        observed = day(folder, source, before, log, existing=item["Amount"])
        return check_range(folder, flag, observed, before, item["Amount"])
    require(not goods, "Expected an empty ash bin")
    if not returning:
        observed = day(folder, source, before, log, control=control)
        if control:
            require("reason=unsafe_route" in observed and "reason=no_clean_ash_target" in observed and
                    "wildfire_ash_pickup " not in observed, "Unexpected control trip")
            return
        file = folder/"carrying.timber"
        _, trip = world(file)
        worker, index, grade = carried(trip, flag)
        require(bins(trip) == (flag, []), "Premature inventory credit")
        quantity, actual = before[index]
        require(grade == actual, "Pickup differs from ground contamination")
        del before[index]
        if quantity > 1:
            before[index] = (quantity - 1, grade)
        require(deposits(file) == before, "Field loss differs from first receipt")
    else:
        require("ASH returned after reload" in log and "wildfire_ash_pickup " not in log,
                "Incomplete return or duplicate pickup")
        worker, index, grade = carried(original, flag)
        require(carried(start, flag) == (worker, index, grade), "Loaded worker changed")
        for key in ("GoodCarrier", "GoodReserver", JOB):
            require(start[worker]["Components"][key] == original[worker]["Components"][key],
                    "Different saved component " + key)
    delivered = folder/"delivered.timber"
    require(Reading(delivered, 128).tick == 1008, "First delivery timing changed")
    _, after = world(delivered)
    require(bins(after) == (flag, [UNIT]) and deposits(delivered) == before, "Deposit mismatch")
    row = after[worker]["Components"]
    require(not row.get("GoodCarrier", {}).get("CarriedGood"), "Worker still has cargo after deposit")
    # A second trip can start in the same game update as the deposit.
    if JOB in row:
        next_job = row[JOB]
        seat = row["GoodReserver"]["CapacityReservation"]
        require(next_job["Phase"] == 1 and next_job["Workplace"] == flag and
                before[next_job["Cell"]][1] == next_job["AshContamination"] > 0 and
                seat["Inventory"] == flag + ":Wildfire.FertileAshOutput" and seat["GoodAmount"] == UNIT,
                "Next reservation does not match an available tainted deposit")
    else:
        require(TAINTED not in str(row.get("GoodReserver")), "Unreleased reservation")
    print("First delivery", index, "band", grade, "remaining deposits", len(before))


def compare(cleanup, control):
    source = cleanup/"copy"/(cleanup.name+".timber")
    for folder, priority in ((cleanup, "cleanup"), (control, "cleanup-control")):
        require((folder/"collect-ash").read_text() == priority, "Wrong comparison order")
        audit(folder, source)
    bundle = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(cleanup/bundle) == digest(control/bundle), "Different shaders")
    require(native_fields(cleanup/"opening.timber") == native_fields(control/"opening.timber"),
            "Different initial soil or water")
    a, b = native_fields(cleanup/"end.timber"), native_fields(control/"end.timber")
    require(a["water"] == b["water"], "Different native water contamination")
    require(len(a["soil"]) == len(b["soil"]), "Different native soil dimensions")
    changes = [(x, y) for x, y in zip(a["soil"], b["soil"]) if x != y]
    require(changes and all(x < y for x, y in changes), "Expected reduced soil pollution")
    print("Soil contamination lower at", len(changes), "entries, including",
          sum(x == 0 for x, _ in changes), "at zero. Water contamination identical.")


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(Path(sys.argv[2]), Path(sys.argv[3]))
    else:
        audit(Path(sys.argv[1]), Path(sys.argv[2]))
