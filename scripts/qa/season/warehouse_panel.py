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
    return states


def check_panel(log, staffed, *, prepared=False):
    # DISTRICT records the dispatcher's view of personnel. During a closure it
    # can truthfully say no keeper while the selected panel must explain why.
    states = availability(log)
    if not prepared:
        require("Unsafe heat" in states.values(), "Warehouse fire never reached the bell")
    panels = [(int(step), text) for step, text in re.findall(r"^WAREHOUSE_PANEL tick=(\d+) text=(.+)$", log, re.M)]
    require(panels and len(panels) == log.count("WAREHOUSE_PANEL "), "Missing selected bell panel")
    times = [tick for tick, _ in panels]
    require(times == sorted(times) and times[-1] <= 250, "Invalid panel clock")
    # The panel can refresh several times in a step. Check each observed
    # label, including the previous one if the bell changed without a refresh.
    labels = {}
    for tick, text in panels:
        labels.setdefault(tick, []).append(text)
    current = ""
    reason = None
    for tick in sorted(states.keys() | labels.keys()):
        reason = states.get(tick, reason)
        updates = labels.get(tick, [current])
        current = updates[-1]
        for text in updates:
            if reason:
                require(text.startswith(reason + " has closed this bell.")
                        and "keeper" not in text.lower(), "Bell panel disagrees with closure")
            else:
                require(text.startswith("Keepers assigned: ") or " / Staffed workplaces " in text, "Missing open bell panel")
    print("Bell availability", states)
    require(any("No keeper assigned." in s for _, s in panels), "Missing vacant keeper")
    require(any("Waiting for the keeper" in s for _, s in panels), "Missing keeper travel")
    if staffed:
        active = [s.lower() for _, s in panels if (m := re.search(r"58 opted in · (\d+) staffed /", s)
                  or re.search(r"Staffed workplaces (\d+)/58 · ", s))
                  and 0 < int(m[1]) <= 58]
        if prepared:
            require(any("collecting water at the shore" in s for s in active), "Missing shore dispatch")
            require(any(re.search(r"\b(?:delivering 1|1 delivering)\b", s) for s in active),
                    "Missing shore delivery")
            return
        for phase in ("collecting spare water", "carrying water", "returning from duty"):
            require(any(phase in s for s in active), "Missing staffed trip phase " + phase)
    else:
        require(any("Enable fire brigade duty" in s and ("0 opted in · 0 staffed" in s or "Staffed workplaces 0/0" in s) for _, s in panels),
                "Missing brigade opt-in guidance")


def check_reserve(log, closing, deposits):
    bell, = [e for e in closing if e["Template"] == "Wildfire.FireBell.Folktails"]
    reserve = bell["Components"].get("Inventory:Wildfire.BucketReturns", {})
    goods = reserve.get("Storage", {}).get("Goods", [])
    displayed = re.findall(r"^WAREHOUSE_PANEL .*(?:Water at bell|Returned water(?: at the bell ·)?) "
                           r"([0-3])/3(?: \(\+[1-3]\))?(?: /|$)", log, re.M)
    require(displayed and displayed[0] == "0", "Missing empty bell at opening")
    water = int(displayed[-1])
    require(water <= deposits and goods == ([{"Good": "Water", "Amount": water}] if water else []),
            "Bell reserve disagrees with deposits or dawn save")
    print("Returned water stored at bell", water)


def check_survey(log, mode):
    require(mode in ("paper-room", "paper-dry"), "Unexpected shoreline trial")
    surveys = re.findall(r"^BANK_SURVEY tick=(\d+) moved=(\w+) target=(\S+) icon=(\w+) text=(.+)$", log, re.M)
    require(len(surveys) == log.count("BANK_SURVEY ") == 1 and surveys[0][0] == "3", "Missing settled shore check")
    _, moved, target, icon, text = surveys[0]
    if mode == "paper-room":
        # Both banks are equidistant from the bell. Dispatch starts at work
        # and may quite reasonably take the other side of the pond.
        require(moved == icon == "True" and target in ("94.50,5.00,68.50", "96.50,5.00,68.50"),
                "Locator missed the pond bank")
        require("Volunteers still need a safe route" in text, "Missing route caveat")
    else:
        require(moved == icon == "False" and "No pickup within 16 tiles" in text and "0.2 m" in text,
                "Empty basin needs guidance without moving the camera")
    cleared = re.findall(r"^BANK_CLEARED tick=(\d+)$", log, re.M)
    require(len(cleared) == 1 and 3 < int(cleared[0]) <= 250, "Locator did not clear")
