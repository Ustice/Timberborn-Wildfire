"""Saved power, equipment and staffing evidence for the day 216 Smoke Fan trials."""
import re
from dataclasses import dataclass

from check import owned_field, player_steps, require
from fire_clock import Clock, check_elapsed
from rebuild import read_save, world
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


def fan_credit(fan, stopped, *, x=70):
    parts = fan["Components"]
    block = parts["BlockObject"]
    require(block["Coordinates"] == dict(X=x, Y=56, Z=16) and block.get("Orientation", "Cw0") == "Cw0",
            "Fan outlet moved off the sampled street")
    require(parts.get("PausableBuilding", {}).get("Paused", False) is stopped, "Wrong saved fan state")
    credit = parts["Wildfire.SmokeFan"]["Fraction"]
    require(type(credit) is int and 0 <= credit < 1000, "Invalid fan fraction")
    return credit


def shared_drive(entities, *, paused=False):
    wheel = wheel_id(entities, paused)
    machine, = (e for e in entities.values() if e["Template"] == "Numbercruncher.IronTeeth")
    fan, = (e for e in entities.values() if e["Template"] == "Wildfire.SmokeFan.IronTeeth")
    # The shared shaft trials sample a horizontal strip. Older fans load level by default.
    require(fan["Components"]["Wildfire.SmokeFan"].get("Updraft", False) is False,
            "Expected a horizontal fan outlet on the shared shaft")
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
        require(fan_credit(original, stopped=True) == parked_credit, "Parked fan changed credit")
        return Drive(fan_credit(fan, stopped, x=69), crew, wheel, original["Id"])
    fan, = fans
    return Drive(fan_credit(fan, stopped), crew, wheel, fan["Id"])


def saved_drive(path):
    _, entities = world(path)
    drive = street_drive(entities)
    return drive.credit, drive.crew


def fan_clock(state, update):
    runtime = state["WildfireRuntime"]
    _, tick, seed = owned_field(runtime["Snapshot"].splitlines(), 128)
    require(state["DayNightCycle"]["DayNumber"] == 216 and seed == 2651073017, "Wrong shared wheel settlement")
    return Clock(tick, runtime["FirePhaseTicks"], update)


def check_plume_clock(opening, closing, events, ticks):
    # Both saves are on day 216. A fan may take several steps to reach
    # full power, so only the tail of the dispatch trace has plume samples.
    start, end = (fan_clock(s, round(768 * s["DayNightCycle"]["DayProgress"])) for s in (opening, closing))
    check_elapsed(start, end, events)
    require(events and end.time - start.time == events[-1][0], "Fan save missed the final dispatch")
    require(ticks and ticks == [tick for _, tick in events[-len(ticks):]], "Fan plume missed the final dispatch")


def shaft_receipts(log, initial, final, resume):
    rows = [line for line in log.splitlines() if line.startswith(("FAN start ", "FAN held=", "FAN shared "))]
    require(len(rows) == 3, "Expected one start, pause and shared stroke")
    require(rows[0].startswith(f"FAN start credit={initial} "), "Fraction not restored at startup")
    held, shared = rows[1:] if resume else (rows[2], rows[1])
    stroke = re.fullmatch(r"FAN shared supply=(\d+) demand=(\d+) fan=(\d+) load=(\d+) power=(\d+) "
                          r"before=(\d+) after=(\d+)", shared)
    require(stroke and held == f"FAN held=4 credit={initial if resume else final} power=0",
            "Expected one shared stroke and four stopped observations in order")
    supply, demand, fan, load, power, before, after = map(int, stroke.groups())
    require(0 < supply < demand and fan == 50 and load == 500 and demand == fan + load,
            "Expected the fan and Numbercruncher on one overloaded wheel")
    require(power == round(supply * 1000 / demand), "Wrong share of power")
    partial = 2 * power % 1000
    require(partial and (not resume or initial), "Missing partial stroke")
    require(before == initial, "Fraction not restored")
    require(final == after == (initial + partial) % 1000, "Unexpected stroke after load")


def audit_shortage(trial, source, log, *, resume):
    # Both checkpoints are taken on a fire completion. The player clock
    # starts at zero on load, even when native DayProgress rounds down.
    events = player_steps(trial)
    opening, start = read_save(source)
    closing, end = read_save(trial / ("after.timber" if resume else "partial.timber"))
    drive = shared_drive(end, paused=not resume)
    initial = 0
    if resume:
        checkpoint = shared_drive(start, paused=True)
        require(drive.equipment == checkpoint.equipment, "Shared shaft equipment changed on reload")
        initial = checkpoint.credit
    check_elapsed(fan_clock(opening, 0), fan_clock(closing, events[-1][0]), events)
    shaft_receipts(log, initial, drive.credit, resume)
    return dict(before=initial, after=drive.credit)
