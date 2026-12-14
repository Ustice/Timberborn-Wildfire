"""Check the selected bell and the normal-speed response window on a district replay."""
import re
from collections import Counter

from incident import PINE, require


def clock(log):
    readings = re.findall(r"^BELL_CLOCK age=(\d+) update=(\d+) speed=(\d+)$", log, re.M)
    require(len(readings) == len(re.findall("^BELL_CLOCK ", log, re.M)) == 101, "Incomplete bell clock")
    updates = []
    for step, (age, update, speed) in enumerate(readings):
        require(int(age) == step and int(speed) == (1 if step else 0), "Expected pause then normal speed")
        updates.append(int(update))
    # The pine save starts at update 49. Three field steps consume five game updates.
    require(all(update == 49 + (5 * step + 1) // 3 for step, update in enumerate(updates)),
            "Unexpected native updates at default fire cadence")
    return updates


def check_call(log, expected, rows, pours):
    updates = clock(log)
    panels = re.findall(r"^BELL_PANEL age=(\d+) update=(\d+) text=(.*)$", log, re.M)
    require(panels and len(panels) == len(re.findall("^BELL_PANEL ", log, re.M)), "Unreadable bell panel")
    require(all(0 <= int(age) <= 100 and updates[int(age)] <= int(update) <= updates[int(age)] + 1
                for age, update, _ in panels), "Panel outside observed step")
    participant = f"Workplaces allowing brigade duty in this district · {expected} /"
    if not expected:
        require(any(age == "0" and participant in message and "Enable fire brigade duty" in message
                    for age, _, message in panels), "Missing consent warning on the selected bell")
        return
    first = next((int(tick) - PINE.hit for tick, _, phase, *_ in rows if phase == "FetchingWater"), None)
    require(first is not None and 0 <= first <= 100, "No early departure")
    require(any(int(age) <= first and participant in message and "Calling volunteers" in message
                for age, _, message in panels), "Missing participation count or call before departure")
    require(any(participant in message and "collecting water" in message.lower()
                for _, _, message in panels), "Missing pickup status")
    aborts = Counter()
    returning = set()
    for tick, actor, phase, loaded, _, _, _, reason, _ in rows:
        if int(tick) - PINE.hit > 100:
            break
        if phase == "ApproachingFire":
            returning.discard(actor)
        if phase == "Returning" and loaded == "True" and actor not in returning:
            returning.add(actor)
            aborts[reason] += 1
    print("bell first departure step", first, "elapsed game updates", updates[first] - updates[0],
          "pours through step 100", [step for step, _ in pours if step <= 100],
          "loaded turnarounds through step 100", dict(aborts))
