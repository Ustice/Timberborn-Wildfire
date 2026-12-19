"""Read the Warden's actual work and supply transitions on the late oak call."""
import re

from check import require


def check_reopened(log, phases):
    # The review opens six steps before closing. At age 12 the district
    # must already have delivered the water without the Warden using it.
    require(phases[:2] == [("0", "True", "Idle"), ("6", "False", "Idle")],
            "Expected the original Warden to go off duty without a trip")
    ages = [int(age) for age, _, _ in phases]
    require(ages == sorted(ages), "Unordered Warden activity")
    shifts = []
    for age, working, _ in phases:
        if not shifts or shifts[-1][1] != working:
            shifts.append((int(age), working))
    require(len(shifts) == 4 and shifts[2] == (12, "True") and shifts[3] in ((25, "False"), (26, "False")),
            "Expected a second shift from the workday change until hour 17")
    require(all(phase == "Idle" for age, _, phase in phases if int(age) < 12),
            "Warden moved before the shift reopened")
    supply = re.findall(r"^SHIFT_WATER age=(\d+) stock=(\d+) loaded=(\w+)$", log, re.M)
    require(len(supply) >= 2 and supply[0] == ("0", "0", "False") and
            6 < int(supply[1][0]) < 12 and supply[1][1:] == ("5", "False") and
            all(int(age) >= 12 for age, _, _ in supply[2:]),
            "Expected a delivery during the break and an empty pack until reopening")
    return shifts[3][0]


def require_spray_difference(response, control, start, spray):
    require(response.keys() == control.keys(), "Different observation ticks")
    require(spray in response, "Missing spray tick")
    first = next((t for t in sorted(response) if response[t] != control[t]), None)
    if first == spray:
        return
    require(first is not None and first < spray, "No active field difference at the spray")
    # Extending hours affects other workers too. Show the first changed
    # tile without ignoring a pickup or assuming the Warden caused it.
    a, b = response[first], control[first]
    i = min(i for i in a.keys() | b.keys() if a.get(i) != b.get(i))
    xyz = (i % 128, i // 128 % 128, i // (128 * 128))
    raise ValueError(f"Active field changed at age {first-start} before spray at {spray-start}. "
                     f"First differing cell {xyz} had {a.get(i)} in the response and {b.get(i)} in the control")
