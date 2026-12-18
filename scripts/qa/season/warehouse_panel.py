"""Selected Fire Bell in the paired paper district, from vacancy through heat closure."""
import re

from check import require


def availability(log):
    events = re.findall(r"^BELL_LINK tick=(\d+) district=True instant=True operational=(True|False) "
                        r"hot=(True|False) damage=(True|False) (.+)$", log, re.M)
    require(events and len(events) == log.count("BELL_LINK "), "Lost district or unreadable bell connection")
    require(events[0][:4] == ("0", "True", "False", "False"), "Bell must start open and safe")
    states = {}
    previous = -1
    for step, operational, hot, damage, entrance in events:
        tick = int(step)
        require(previous < tick <= 250 and entrance == events[0][-1], "Bell clock or entrance changed")
        previous = tick
        reason = "Unsafe heat" if hot == "True" else "Fire damage" if damage == "True" else None
        require((operational == "False") == bool(reason), "Unexplained bell availability")
        states[tick] = reason
    require("Unsafe heat" in states.values(), "Warehouse fire never reached the bell")
    return states


def check_panel(log, staffed):
    # DISTRICT records the dispatcher's view of personnel. During a closure it
    # can truthfully say no keeper while the selected panel must explain why.
    states = availability(log)
    panels = [(int(step), text) for step, text in re.findall(r"^WAREHOUSE_PANEL tick=(\d+) text=(.+)$", log, re.M)]
    require(panels and len(panels) == log.count("WAREHOUSE_PANEL "), "Missing selected bell panel")
    times = [tick for tick, _ in panels]
    require(times == sorted(times) and times[-1] <= 250, "Invalid panel clock")
    # Several UI updates can share one fire step. Match the settled label at each change.
    labels = dict(panels)
    current = ""
    reason = None
    for tick in sorted(states.keys() | labels.keys()):
        reason = states.get(tick, reason)
        current = labels.get(tick, current)
        if reason:
            require(current.startswith(reason + " has closed this bell. It cannot call volunteers. / ")
                    and "keeper" not in current.lower(), "Bell panel disagrees with closure")
        else:
            require(current.startswith("Keepers assigned: "), "Missing open bell panel")
    print("Bell availability", states)
    require(any("0/1. / No keeper assigned." in s for _, s in panels), "Missing vacant keeper")
    require(any("1/1. / Waiting for the keeper" in s for _, s in panels), "Missing keeper travel")
    if staffed:
        active = [s for _, s in panels if (m := re.search(r"58 opted in · (\d+) staffed /", s))
                  and 0 < int(m[1]) <= 58]
        for phase in ("collecting spare water", "carrying water", "returning from duty"):
            require(any(phase in s for s in active), "Missing staffed trip phase " + phase)
    else:
        require(any("Enable fire brigade duty" in s and "0 opted in · 0 staffed" in s for _, s in panels),
                "Missing brigade opt-in guidance")


def check_reserve(log, closing, deposits):
    bell, = [e for e in closing if e["Template"] == "Wildfire.FireBell.Folktails"]
    reserve = bell["Components"].get("Inventory:Wildfire.BucketReturns", {})
    goods = reserve.get("Storage", {}).get("Goods", [])
    displayed = re.findall(r"^WAREHOUSE_PANEL .*Returned water at the bell · ([0-3])/3 /", log, re.M)
    require(displayed and displayed[0] == "0", "Missing empty bell at opening")
    water = int(displayed[-1])
    require(water <= deposits and goods == ([{"Good": "Water", "Amount": water}] if water else []),
            "Bell reserve disagrees with deposits or dawn save")
    print("Returned water stored at bell", water)
