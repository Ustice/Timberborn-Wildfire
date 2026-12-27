"""Reconcile the saved Fire Bell crew and count places after each observed fire step."""
from itertools import groupby

from incident import PINE, require

PHASES = {3: "Returning", 4: "FetchingWater", 5: "AwaitingCredit", 6: "ApproachingFire", 7: "AwaitingApplication"}


def check_reloaded_crew(rows, start, assignments, *, unassigned=()):
    # The checkpoint audit already matched physical cargo to these jobs.
    # Require each live executor to resume in that role before time advances.
    expected = {}
    for actor, (trip, binding, *_) in assignments.items():
        phase = trip["Phase"]
        require(phase in PHASES, "Unknown saved brigade phase")
        loaded = trip["ReturnOnly"] if phase == 3 else phase in (6, 7)
        expected[actor] = PHASES[phase], str(loaded), "True", str(binding["Assigned"])
    opening = [(actor, (phase, loaded, owned, bound)) for tick, actor, phase, loaded, owned, bound, *_ in rows
               if int(tick) == start]
    require(rows and int(rows[0][0]) == start and len(opening) == len(expected) and dict(opening) == expected,
            "Opening duties differ from the saved crew")
    check_runner_limit(rows, unassigned=unassigned)


def duty_steps(rows):
    # DistrictWatch visits workers in entity order. Retain every transition
    # for labor and cargo, but compare simultaneous counts only after the step.
    last = -1
    for tick, changes in groupby(rows, lambda row: int(row[0])):
        require(tick > last, "Unordered duty observations")
        last = tick
        yield tick, changes


def check_duty(phase, loaded, owned, bound):
    require(owned == str(phase != "Idle"), "Duty phase and executor ownership disagree")
    require(loaded in ("True", "False") and bound in ("True", "False") and
            (loaded == "False" or bound == "True"), "Invalid or unassigned bucket")
    if phase in ("FetchingWater", "AwaitingCredit"):
        require(loaded == "False" and bound == "True", "Expected an assigned empty bucket before pickup")
    elif phase in ("ApproachingFire", "AwaitingApplication"):
        require(loaded == "True", "Expected water during delivery")
    else:
        # A volunteer can stand down with water and retry when storage opens.
        require(phase in ("Idle", "Returning", "Outbound", "AtPoint"), "Unknown volunteer duty")


def check_runner_limit(rows, *, unassigned=()):
    """A loaded deposit is independent. An empty walk home still takes a place."""
    crew = set()
    legacy = set(unassigned)
    for tick, changes in duty_steps(rows):
        for _, actor, phase, loaded, owned, bound, *_ in changes:
            check_duty(phase, loaded, owned, bound)
            if phase != "Returning":
                legacy.discard(actor)
            if phase == "Idle" or phase == "Returning" and loaded == "True":
                crew.discard(actor)
            elif actor not in legacy:
                crew.add(actor)
        require(len(crew) <= 3, f"More than three Fire Bell runners at step {tick-PINE.hit}")
    require(not crew, "Fire Bell runners still on duty at dawn")
