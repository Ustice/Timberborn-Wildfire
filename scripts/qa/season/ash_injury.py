"""Follow overlapping reservations when a gatherer loses the flag job with ash in hand."""
from ash import same_ash
from ash_balance import has_ash_claim, stock
from check import Reading, player_steps, require
from deck import world
from idle_fire import injury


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
    job = outbound["Wildfire.AshHarvestExecutor"]
    require(job["Phase"] == 1 and job["Workplace"] == trip.source_job["Workplace"] and
            job["AshContamination"] == trip.source_job["AshContamination"] and
            outbound["GoodReserver"] == slot and not outbound.get("GoodCarrier", {}).get("CarriedGood"),
            "Expected a second booking before pickup")
    interrupted, second = carrying("interrupted")
    check_interruption(outbound, interrupted[other]["Components"])
    released, release = carrying("released")
    check_released(released[other]["Components"])
    for worker in (carrier, other):
        check_released(final[worker]["Components"])

    require(start.tick == first <= overlap == second <= release <= end_tick, "Unexpected interruption timing")
    require([t for _, t in player_steps(folder) if t <= end_tick] == list(range(first + 1, end_tick + 1)),
            "Missing fire steps during delivery")
