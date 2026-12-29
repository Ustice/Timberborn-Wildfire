"""Saved power, equipment and staffing evidence for the day 216 Smoke Fan trials."""
import re
from dataclasses import dataclass

from check import require
from rebuild import world
from traffic import require_paths


@dataclass(frozen=True)
class Drive:
    credit: int
    crew: frozenset[str]
    wheel: str
    original_fan: str
    machine: str | None = None

    @property
    def equipment(self):
        return self.wheel, self.original_fan, self.machine


def wheel_id(entities, paused):
    wheel, = (e for e in entities.values() if e["Template"] == "LargePowerWheel.IronTeeth")
    require(wheel["Components"].get("PausableBuilding", {}).get("Paused", False) is paused, "Wrong saved wheel state")
    return wheel["Id"]


def fan_credit(fan, stopped):
    parts = fan["Components"]
    require(parts.get("PausableBuilding", {}).get("Paused", False) is stopped, "Wrong saved fan state")
    credit = parts["Wildfire.SmokeFan"]["Fraction"]
    require(0 <= credit < 1000, "Invalid fan fraction")
    return credit


def shared_drive(entities, *, paused=False):
    wheel = wheel_id(entities, paused)
    machine, = (e for e in entities.values() if e["Template"] == "Numbercruncher.IronTeeth")
    fan, = (e for e in entities.values() if e["Template"] == "Wildfire.SmokeFan.IronTeeth")
    assigned, inside, working = set(), set(), set()
    for actor, entity in entities.items():
        parts = entity["Components"]
        if parts.get("Worker", {}).get("Workplace") == wheel:
            assigned.add(actor)
        if parts.get("Enterer", {}).get("CurrentBuilding") == wheel:
            inside.add(actor)
        manager = parts.get("BehaviorManager", {})
        if (manager.get("RunningBehavior") == wheel + ":WorkWorkplaceBehavior" and
                manager.get("RunningExecutorId") == "WorkExecutor"):
            working.add(actor)

    if paused:
        require(not (assigned or inside or working), "Worker retained by paused wheel")
    else:
        require(len(assigned) == 4 and assigned == inside == working, "Shared wheel crew is not working inside")
    return Drive(fan_credit(fan, False), frozenset(assigned), wheel, fan["Id"], machine["Id"])


def street_drive(entities, *, stopped=False, parked_credit=None, wired=False):
    require_paths(entities.values(), [(69, 58, 16), (70, 58, 16), (71, 58, 16), (72, 58, 16),
                                      (70, 59, 16), (70, 60, 16)])
    if wired:
        return shared_drive(entities)

    # The ordinary 50 HP street can start while workers are still arriving.
    wheel = wheel_id(entities, False)
    crew = frozenset(actor for actor, e in entities.items()
                     if e["Components"].get("Worker", {}).get("Workplace") == wheel)
    require(crew, "Wheel is unstaffed")
    fans = [e for e in entities.values() if e["Template"] == "Wildfire.SmokeFan.IronTeeth"]
    if parked_credit is not None:
        # The near treatment adds a fan. Track the parked original across the fork.
        fan, original = sorted(fans, key=lambda f: f["Components"]["BlockObject"]["Coordinates"]["X"])
        for unit, x in [(fan, 69), (original, 70)]:
            require(unit["Components"]["BlockObject"]["Coordinates"] == dict(X=x, Y=56, Z=16), "Fan moved")
        require(fan_credit(original, stopped=True) == parked_credit, "Parked fan changed credit")
    else:
        fan, = fans
        original = fan
    return Drive(fan_credit(fan, stopped), crew, wheel, original["Id"])


def saved_drive(path):
    _, entities = world(path)
    drive = street_drive(entities)
    return drive.credit, drive.crew


def audit_shortage(trial, source, log, *, resume):
    shared = re.findall(r"^FAN shared supply=(\d+) demand=(\d+) fan=(\d+) load=(\d+) power=(\d+) "
                        r"before=(\d+) after=(\d+)$", log, re.M)
    require(len(shared) == 1, "Expected one shared stroke")
    supply, demand, fan, load, power, before, after = map(int, shared[0])
    require(0 < supply < demand and fan == 50 and load == 500 and demand == fan + load,
            "Expected the fan and Numbercruncher on one overloaded wheel")
    require(power == round(supply * 1000 / demand), "Wrong share of power")
    partial = 2 * power % 1000
    if resume:
        _, start = world(source)
        _, end = world(trial / "after.timber")
        checkpoint = shared_drive(start, paused=True)
        drive = shared_drive(end)
        require(drive.equipment == checkpoint.equipment, "Shared shaft equipment changed on reload")
        initial = checkpoint.credit
    else:
        _, end = world(trial / "partial.timber")
        drive = shared_drive(end, paused=True)
        initial = 0
    final = drive.credit
    require(partial and (not resume or initial), "Missing partial stroke")
    require(before == initial and f"FAN start credit={initial} " in log, "Fraction not restored")
    require(final == after == (initial + partial) % 1000, "Unexpected stroke after load")
    held = f"FAN held=4 credit={initial if resume else final} power=0"
    require(log.count(held) == log.count("FAN shared ") == 1 and (log.index(held) < log.index("FAN shared ")) == resume,
            "Expected one shared stroke and four stopped steps in order")
    return dict(before=initial, after=final)
