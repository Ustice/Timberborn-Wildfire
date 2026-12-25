"""Follow the unedited ash field after an Iron Teeth grove burn."""
import re
from pathlib import Path

from check import Reading, check_archive, check_package, digest, observed_steps, require
from deck import at, world


def stock(entities):
    flag = at(entities, "GathererFlag.IronTeeth", 59, 65, 16)
    inventory = flag["Components"].get("Inventory:Wildfire.FertileAshOutput", {})
    return sum(g["Amount"] for g in inventory.get("Storage", {}).get("Goods", []) if g["Good"] == "FertileAsh")


def field(reading):
    return sum((word >> 9) & 7 for word in reading.air)


def same_ash(a, b):
    # Strength and contamination occupy the same six bits in every cell.
    return len(a.air) == len(b.air) and all(not ((x ^ y) & (63 << 9)) for x, y in zip(a.air, b.air))


def check_deposit(released, flag, seat):
    require("FertileAsh" not in str(released.get("GoodCarrier")), "Unreleased cargo")
    next_job = released.get("Wildfire.AshHarvestExecutor")
    if next_job:
        # The workplace may assign the newly exposed crop tile on the deposit tick.
        require(next_job["Phase"] == 1 and next_job["Cell"] in (67 + 128*(52 + 128*16), 70 + 128*(53 + 128*16)) and
                next_job["Workplace"] == flag and released["GoodReserver"]["CapacityReservation"] == seat,
                "Unexpected second job or reservation")
    else:
        require("FertileAsh" not in str(released.get("GoodReserver")), "Unreleased reservation")


def check_first_delivery(folder, start, before):
    carrying = folder / "carrying.timber"
    delivered = folder / "delivered.timber"
    _, in_transit = world(carrying)
    _, after = world(delivered)
    flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)["Id"]
    worker, = [e for e in in_transit.values() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    c = worker["Components"]
    job = c["Wildfire.AshHarvestExecutor"]
    unit = {"Good": "FertileAsh", "Amount": 1}
    require(job["Phase"] == 4 and job["Workplace"] == flag, "Wrong harvest destination")
    require(c["GoodCarrier"]["CarriedGood"]["GoodAmount"] == unit, "Missing native cargo")
    seat = c["GoodReserver"]["CapacityReservation"]
    require(seat["Inventory"] == flag + ":Wildfire.FertileAshOutput" and seat["GoodAmount"] == unit,
            "Wrong capacity reservation")
    require(stock(in_transit) == 0 and stock(after) == 1, "Expected first deposit")
    check_deposit(after[worker["Id"]]["Components"], flag, seat)
    for file in (carrying, delivered):
        read = Reading(file, 128)
        changes = [(i, ((a >> 9) & 7) - ((b >> 9) & 7))
                   for i, (a, b) in enumerate(zip(start.air, read.air)) if ((a ^ b) >> 9) & 7]
        require(changes == [(job["Cell"], 1)], "Ash removal differs from cargo")
    print("First receipt verified at", job["Cell"])


def check_return(folder, log, source):
    require("ASH returned after reload" in log and "ASH phase=Returning stored=0" in log, "Missing return")
    expected, before = world(source)
    restored, opening = world(folder / "opening.timber")
    require(expected == restored and stock(opening) == 0, "Changed field or stock")
    worker, = [key for key, e in before.items() if "Wildfire.AshHarvestExecutor" in e["Components"]]
    for component in ("GoodCarrier", "GoodReserver", "Wildfire.AshHarvestExecutor"):
        require(before[worker]["Components"][component] == opening[worker]["Components"][component],
                "Changed " + component)
    delivered = folder / "delivered.timber"
    _, final = world(delivered)
    paid = Reading(source, 128)
    require(stock(final) == 1 and field(paid) == 40 and same_ash(Reading(delivered, 128), paid),
            "Deposit changed the field or lost cargo")
    job = before[worker]["Components"]
    check_deposit(final[worker]["Components"], job["Wildfire.AshHarvestExecutor"]["Workplace"],
                  job["GoodReserver"]["CapacityReservation"])
    print("Returning job, cargo and reservation matched. One delivered after restart.")


def check_stumps(folder, settled):
    before = world(folder / "settled.timber")[1]
    after = world(folder / "cleared.timber")[1]
    cleared = Reading(folder / "cleared.timber", 128)
    for x, ash, fuel in ((72, 1, 0), (73, 1, 0), (63, 0, 2)):
        stump = at(before, "Oak", x, 52, 16)
        c = stump["Components"]
        require(c["LivingNaturalResource"]["IsDead"] and c["Yielder:Cuttable"]["Yield"]["Amount"] == 0
                and stump["Id"] not in after, "Expected removal of a dead stump")
        i = x + 128*(52 + 128*16)
        require(((settled.air[i] >> 9) & 7) == ash, "Unexpected initial ash at stump")
        require((settled.cells[i] & 15) == fuel and (cleared.cells[i] & 15) == 0,
                "Expected remaining stump fuel to leave with the tree")
    require(cleared.tick > settled.tick and same_ash(settled, cleared), "Ash changed during stump removal")
    print("Three stumps removed, all ash amounts and contamination unchanged")


def check_settling(folder, start):
    # The first step settles the suspended unit into the existing deposit
    # below the oak. No worker has removed any ash yet.
    path = folder / "settled.timber"
    settled = Reading(path, 128)
    upper = 65 + 128*(54 + 128*17)
    changes = {i: ((a >> 9) & 7, (b >> 9) & 7) for i, (a, b) in enumerate(zip(start.air, settled.air))
               if (a ^ b) & (63 << 9)}
    require(settled.tick == start.tick+1 and field(settled) == field(start) == 41 and
            changes == {upper: (1, 0), upper - 128*128: (2, 3)},
            "Unexpected ash change before the first trip")
    _, entities = world(path)
    require(stock(entities) == 0 and not any("Wildfire.AshHarvestExecutor" in e["Components"] for e in entities.values()),
            "Work had already started at the first fire step")
    return settled


def check_survey(log, *, legacy=False):
    readings = re.findall(r"^ASH_FOCUS frame=(\d+) target=\(([^)]+)\)", log, re.M)
    targets = [(int(frame), tuple(map(float, position.split(", ")))) for frame, position in readings]
    near = (66.5, 16, 51.5)
    original = legacy or "ASH_RANGE " not in log
    first, second = ((65.5, 17, 54.5), near) if original else (near, (70.5, 16, 53.5))
    if "ASH_RANGE " in log:
        require("ASH_RANGE ground=True far=True above=False" in log, "Unexpected native range")
    require(targets == [(30, (59.5, 16, 65.5)), (110, first), (190, second), (270, first)],
            "Locator did not visit both deposits and return to the first")
    require(re.findall(r"^ASH_PIN frame=(\d+)", log, re.M) == ["110", "190", "270"] and
            ("ASH_PIN retired" in log or ("ASH_RANGE " in log and "ASH phase=" not in log)), "Missing or stale locator marker")
    reports = [line for line in log.splitlines() if line.startswith("ASH_PANEL ")]
    require(reports and "Find fertile ash  ·  2 nearby" in reports[0] and "protected" not in reports[0].lower() and "Ash storage  0/20" in reports[0]
            and any("Next fertile ash  ·  2 nearby" in line for line in reports), "Wrong flag counts or locator")
    return reports


def check_work_warning(log):
    # Timberborn can restore the berries on a subsequent range refresh.
    rows = re.findall(r"^ASH_ONLY revision=\d+ phase=(\w+) stored=(\d+) warning=(\w+)$", log, re.M)
    departures = [i for i, row in enumerate(rows) if row[0] == "Approaching"]
    require("ASH_ONLY plants=" in log and len(departures) >= 2, "Missing consecutive default trips")
    deliveries = sum(phase == "Returning" for phase, _, _ in rows)
    require(deliveries == len(departures), "Missing collected ash")
    finish = ("Idle", str(deliveries), "True")
    require(finish in rows, "Idle warning did not return after depletion")
    require(all(warning == "False" for _, _, warning in rows[departures[0]:rows.index(finish)]),
            "No-work status interrupted consecutive ash trips")


def check_trips(folder, start, end, log):
    # Depending on farm timing a kohlrabi can be harvested before the
    # gatherer returns, exposing another unit until the farmer replants.
    def index(x, y, z):
        return x + 128 * (y + 128 * z)

    changes = {i: ((a >> 9) & 7) - ((b >> 9) & 7)
               for i, (a, b) in enumerate(zip(start.air, end.air)) if (a ^ b) & (63 << 9)}
    loose, crop = index(66, 51, 16), index(67, 52, 16)
    expected = {loose: 1}
    if "ASH_RANGE " in log:
        expected[index(70, 53, 16)] = 1
    require(changes in (expected, {**expected, crop: 1}), "Unexpected loss or change to protected ash")
    if crop in changes:
        at(world(folder / "settled.timber")[1], "Kohlrabi", 67, 52, 16)
        delivered = world(folder / "delivered.timber")[1]
        require(not any(e["Components"].get("BlockObject", {}).get("Coordinates") ==
                        {"X": 67, "Y": 52, "Z": 16} for e in delivered.values()),
                "Second site was not clear at the first delivery")
    require(log.count("ASH phase=Returning") == len(changes) == stock(world(folder / "end.timber")[1]),
            "Unpaid or missing gathering trip")
    print("Gatherer deposits", len(changes), "remaining on ground", field(end))


def harvest_day(folder, log, day, first_tick, last_tick):
    finish = re.search(rf"^SEASON finished day={day}$", log, re.M)
    require(finish, "Incomplete watch")
    observed = log[:finish.start()]
    # Unity can dispatch once more while quitting after the dawn save.
    # Player clocks stop at the save. Check their entire log for leaked diagnostics.
    trace = log if (folder / "player-package.json").exists() else observed
    steps = [tick for _, tick in observed_steps(folder, trace)]
    require(steps == list(range(first_tick + 1, last_tick + 1)), "Fire step gap")
    return observed


def wait_reasons(observed, flag):
    return set(re.findall(rf"^wildfire_ash_harvest_wait workplace={re.escape(flag)} reason=(\w+)$", observed, re.M))


def audit(folder, source, *, blocked=False):
    check_archive(folder)
    require(digest(folder / "copy" / (folder.name + ".timber")) == digest(source), "Input changed")
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    mode = (folder / "collect-ash").read_text()
    ordinary = mode in ("stumps", "ash-only", "ordinary", "ordinary-before", "ordinary-return")
    if ordinary:
        require("ASH priority=none" in log, "Expected the unchanged default priority")
        for name in ("opening", "delivered", "end"):
            save = folder / (name + ".timber")
            if save.exists():
                flag = at(world(save)[1], "GathererFlag.IronTeeth", 59, 65, 16)
                require(not flag["Components"].get("GatherablePrioritizer", {}).get("PrioritizedGatherable"),
                        "Default gathering changed the flag priority")
    if ordinary or mode in ("survey", "berries", "survey-return"):
        check_package(folder, "SeasonObserver")
    if mode in ("survey-return", "ordinary-return"):
        require(check_package(folder, "SeasonObserver") == check_package(source.parent, "SeasonObserver"),
                "Changed player package across pickup")
    if mode in ("return", "survey-return", "ordinary-return"):
        return check_return(folder, log, source)
    opening = folder / "opening.timber"
    first, before = world(opening)
    require(first == world(source)[0] and stock(before) == 0, "Wrong reload")
    start = Reading(opening, 128)
    end = Reading(folder / "end.timber", 128)
    require(not any((v >> 9) & 7 and (v >> 12) & 7 for v in start.air), "Unexpected tainted deposit")
    require(start.day == 218 and start.tick == 1443 and field(start) == 41, "Wrong opening field")
    require(end.time - start.time == 768 and end.tick == 1904 and end.phase == 4_000_000, "Incomplete day")
    observed = harvest_day(folder, log, 219, start.tick, end.tick)
    require("ASH selected workers=18 stored=0" in observed, "Unexpected gatherer")
    for tag in ("opening", "carrying", "delivered", "end"):
        file = folder / (tag + ".timber")
        if file.exists():
            state = Reading(file, 128)
            print(tag, state.tick, "field", field(state), "flag", stock(world(file)[1]))
    if ordinary or mode in ("survey", "berries"):
        reports = check_survey(observed, legacy=mode == "ordinary-before")
        start = check_settling(folder, start)
        if mode == "stumps":
            check_stumps(folder, start)
        if ordinary:
            produce = re.findall(r"^ASH_BERRIES amount=([1-9]\d*) stock=[1-9]\d* type=Produced$", observed, re.M)
            if mode == "ash-only":
                check_work_warning(observed)
            else:
                require(produce, "Expected native berry gathering alongside the ash opportunity")
            print("Berries produced", sum(map(int, produce)))
            if mode == "ordinary-before":
                require("ASH phase=" not in observed and same_ash(end, start) and stock(world(folder/"end.timber")[1]) == 0,
                        "Pre-fix baseline unexpectedly collected ash")
                return
        if mode == "berries":
            flag = at(world(folder / "end.timber")[1], "GathererFlag.IronTeeth", 59, 65, 16)
            require(flag["Components"]["GatherablePrioritizer"]["PrioritizedGatherable"] == "ContaminatedAshField"
                    and re.search(r"^ASH_BERRIES amount=[1-9]\d* stock=[1-9]\d* type=Produced$", log, re.M),
                    "Missing ordinary harvest while prioritizing unavailable ash")
            require("ASH priority=ContaminatedAsh" in log and "ASH phase=" not in log and
                    same_ash(end, start) and stock(world(folder/"end.timber")[1]) == 0,
                    "Gatherer took an unrequested deposit")
            return
        require(any("Ash storage  1/20" in row for row in reports), "First delivery did not reach the panel")
        if mode == "survey":
            jobs = re.findall(r"^ASH_WORK phase=(\w+) warning=(\w+)$", observed, re.M)
            active = [(phase, warning) for phase, warning in jobs if phase != "Idle"]
            require({"Approaching", "Returning"} <= {phase for phase, _ in active} and
                    all(warning == "False" for _, warning in active), "No-work warning during a real ash trip")
            require(any("1 incoming" in row for row in reports) and
                    not any("incoming" in row and "No loose fertile ash" in row for row in reports),
                    "Conflicting messages during pickup")
            require(any("No loose fertile ash" in row and "incoming" not in row for row in reports),
                    "Missing depletion warning after delivery")
    if blocked:
        flag = at(before, "GathererFlag.IronTeeth", 59, 65, 16)["Id"]
        require("unsafe_route" in wait_reasons(observed, flag) and "ASH phase=" not in observed and
                stock(world(folder / "end.timber")[1]) == 0, "Unexplained idle day")
        require(field(end) == 41, "Blocked day lost ash")
        print("No trip. Route rejected.")
        return
    check_first_delivery(folder, start, before)
    if ordinary or mode == "survey":
        return check_trips(folder, start, end, observed)
    require(field(end) == field(start) - 1 and stock(world(folder / "end.timber")[1]) == 1, "Unexpected final ash balance")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=Path)
    parser.add_argument("source", type=Path)
    parser.add_argument("--blocked", action="store_true", help="Audit the archived pre-fix control")
    args = parser.parse_args()
    audit(args.folder, args.source, blocked=args.blocked)
