"""Follow ash, flag slots and treatment when Injury ends a gathering job."""
from ash import same_ash
from ash_balance import has_ash_claim, stock
from ash_haul import check_hauler, check_pickup, check_return, elapsed
from check import Reading, player_steps, require
from deck import world
from idle_fire import injury
from recovery import at_block, treatment_bed


def check_patient(person):
    require(-.25 <= injury(person) < 0 and not person.get("Worker", {}).get("Workplace"),
            "Expected an injured resident off duty")


def check_interruption(before, after):
    require(before.get("Worker", {}).get("Workplace") == before["Wildfire.AshHarvestExecutor"]["Workplace"] and
            injury(before) == 0, "Expected a healthy gatherer employed at the flag")
    check_patient(after)
    require(injury(after) == -.25, "Expected one native Injury")
    for person in (before, after):
        require(person["BehaviorManager"].get("RunningExecutorId") == "AshHarvestExecutor",
                "Lost the gatherer executor inside the callback")
    for part in ("Wildfire.AshHarvestExecutor", "GoodReserver", "GoodCarrier"):
        require(before.get(part) == after.get(part), "Injury callback changed the job, slot or load")


def check_released(person):
    check_patient(person)
    # An off-duty worker can already have a stock claim for drinking.
    claims = person.get("GoodReserver", {})
    require("Wildfire.AshHarvestExecutor" not in person and
            person["BehaviorManager"].get("RunningExecutorId") != "AshHarvestExecutor" and
            "CapacityReservation" not in claims and not person.get("GoodCarrier", {}).get("CarriedGood"),
            "Interrupted gatherer kept a job, slot or load")
    require(not has_ash_claim(person), "Kept an ash claim")


def check_injuries(folder, trip, opening, final, start, end_tick):
    initial_stock = stock(opening)
    carrier = trip.worker
    original = opening[carrier]["Components"]
    slot = original["GoodReserver"]
    destination = slot["CapacityReservation"]["Inventory"]

    def carrying(name):
        path = folder / (name + ".timber")
        rows = world(path)[1]
        trip.check(rows, destination)
        check_patient(rows[carrier]["Components"])
        reading = Reading(path, 128)
        require(stock(rows) == initial_stock and same_ash(start, reading), "Changed ash before delivery")
        return rows, reading.tick

    injured, first = carrying("injured")
    check_interruption(original, injured[carrier]["Components"])
    both, overlap = carrying("overlap")
    other, = [key for key, row in both.items()
              if key != carrier and "Wildfire.AshHarvestExecutor" in row["Components"]]
    outbound = both[other]["Components"]
    trip.check_assignment(other, outbound, phase=1)
    require(outbound["Wildfire.AshHarvestExecutor"]["Workplace"] == trip.source_job["Workplace"] and
            outbound["GoodReserver"] == slot and not outbound.get("GoodCarrier", {}).get("CarriedGood"),
            "Expected a second booking before pickup")
    interrupted, second = carrying("interrupted")
    replacement = interrupted[other]["Components"]
    trip.check_assignment(other, replacement, phase=1)
    check_interruption(outbound, replacement)
    released, release = carrying("released")
    check_released(released[other]["Components"])
    for worker in (carrier, other):
        check_released(final[worker]["Components"])

    require(start.tick == first <= overlap == second <= release <= end_tick, "Unexpected interruption timing")
    check_fire_steps(folder, first, end_tick)


def check_before_demolition(folder, trip, opening, start):
    original = opening[trip.worker]["Components"]
    path = folder / "injured.timber"
    injured = world(path)[1]
    reading = Reading(path, 128)
    trip.check(injured, original["GoodReserver"]["CapacityReservation"]["Inventory"])
    check_interruption(original, injured[trip.worker]["Components"])
    require((reading.tick, reading.time) == (start.tick, start.time) and
            stock(injured) == stock(opening) and same_ash(start, reading),
            "Injury advanced the fire or changed ash before demolition")
    patient = injured[trip.worker]["Components"]
    require(patient["Character"]["Position"] == original["Character"]["Position"], "Injury moved the gatherer")
    return patient


def check_stranded(before, after):
    for patient in (before, after):
        check_patient(patient)
        require(injury(patient) == -.25, "Lost the injury before the first tick")
    require(before["Character"]["Position"] == after["Character"]["Position"],
            "Stranded gatherer moved while paused")


def check_set_down(patient, pile):
    require(at_block(patient, pile), "Ash was not set down at the stranded gatherer")


def check_treatment(folder, worker, final, start, end_tick):
    path = folder / "treatment.timber"
    treated = world(path)[1]
    reading = Reading(path, 128)
    require(reading.tick > end_tick and same_ash(start, reading), "Field ash changed on the way to treatment")
    check_released(treated[worker]["Components"])
    treatment_bed(treated, worker)
    check_pickup(final, treated)
    return reading.tick


def check_fire_steps(folder, first, last):
    require(last > first and [t for _, t in player_steps(folder) if t <= last] == list(range(first + 1, last + 1)),
            "Missing fire steps during recovery")


def check_delivery(folder, before, opening, start, mode):
    file = folder / "after.timber"
    final = world(file)[1]
    end = Reading(file, 128)
    require(same_ash(start, end), "Delivery changed field ash")
    check_fire_steps(folder, start.tick, end.tick)
    reload = mode == "injury-hauler-reload"
    job = check_return(before, opening, final, off_duty=reload)
    worker, _ = job
    if reload:
        check_stranded(before[worker]["Components"], opening[worker]["Components"])
    if mode != "injury-delivery":
        check_hauler_injury(folder, opening, start, job, reload)
        check_released(final[worker]["Components"])

    patient, = [k for k, row in before.items() if k != worker and row["Template"] == "BeaverAdult"
                and injury(row["Components"]) < 0]
    bed = treatment_bed(before, patient)
    for rows in (opening, final):
        check_released(rows[patient]["Components"])
        require(treatment_bed(rows, patient) == bed, "Lost the original bed")
    points = injury(before[patient]["Components"])
    require(injury(opening[patient]["Components"]) == points < injury(final[patient]["Components"]),
            "Expected continuous recovery through delivery")


def check_hauler_injury(folder, opening, start, job, reload):
    worker, _ = job

    def checkpoint(stage, *, off_duty):
        path = folder / (stage + ".timber")
        rows = world(path)[1]
        reading = Reading(path, 128)
        require(check_hauler(rows, off_duty=off_duty) == job and same_ash(start, reading),
                "Lost the district job or changed ground ash")
        return rows[worker]["Components"], reading

    if reload:
        injured, paused = opening[worker]["Components"], start
    else:
        walking, live = checkpoint("walking", off_duty=False)
        injured, paused = checkpoint("injured", off_duty=True)
        require(start.tick < live.tick and injury(walking) == 0 and elapsed(walking) > elapsed(opening[worker]["Components"]),
                "Expected a healthy district worker walking to the center")
        require((live.tick, live.time) == (paused.tick, paused.time) and
                walking["Character"]["Position"] == injured["Character"]["Position"] and
                walking["BehaviorManager"] == injured["BehaviorManager"], "Walk changed inside Injury callback")
    check_patient(injured)
    require(injury(injured) == -.25, "Expected one native Injury")
    resumed, step = checkpoint("resumed", off_duty=True)
    check_patient(resumed)
    require(step.tick > paused.tick and elapsed(resumed) > elapsed(injured) and
            injured["Character"]["Position"] != resumed["Character"]["Position"],
            "Hauler did not advance along the native walk")
