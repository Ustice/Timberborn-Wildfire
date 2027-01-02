"""Compare a powered Smoke Fan through a save during the warehouse fire."""
import re
import sys
from dataclasses import dataclass
from pathlib import Path

from check import Reading, digest, player_steps, require
from deck import at
from district_weather import read_wind
from fan import audit, records
from fan_circuit import check_wire, sensor_peaks
from fan_drive import saved_drive as saved_drive, street_drive  # Archived comparisons also import saved_drive here.
from fire_clock import check_elapsed
from rebuild import read_save
from saved_stock import stock
from traffic import audit as audit_traffic, logs_in_transit

PULSE = 8
END = 30


@dataclass
class Trace:
    steps: list
    wind: dict
    rows: list


def street(log, start, ticks):
    samples = list(records(log))
    fires = list(records(log, "fire"))
    circuits = list(records(log, "circuit"))
    lines = re.findall(r"^LINE tick=(\d+) levels=(\d+)$", log, re.M)
    require(len(samples) == len(fires) == len(circuits) == len(lines) == len(ticks) == END + 1 - start,
            "Missing or extra street reading")
    rows = []
    for i, (sample, fire, circuit, line, tick) in enumerate(zip(samples, fires, circuits, lines, ticks), start):
        require(sample["sample"] == fire["fire"] == circuit["circuit"] == i and
                sample["tick"] == int(line[0]) == tick, "Street readings out of order")
        require(not sample["emitted"], "Injected smoke during the fire")
        levels = int(line[1])
        bands = [(levels >> (3 * n)) & 7 for n in range(sample["reach"])]
        require(not levels >> (3 * len(bands)) and
                (sum(bands[:2]), sum(bands[2:])) == (sample["near"], sample["downstream"]),
                "Fan strip disagrees with smoke totals")
        # Local frame and renderer counters restart with the observer.
        del sample["angle"], sample["revision"]
        rows.append(dict(sample, **fire, **circuit, levels=levels))
    return rows


def trace(folder, start):
    require((folder / "traffic").read_text() == "1", "Expected normal street traffic")
    audit_traffic(folder, complete=True)
    steps = player_steps(folder)
    ticks = [tick for _, tick in steps]
    wind = read_wind((folder / "wind.tsv").read_text(), ticks, held=False)
    log = (folder / "game.log").read_text()
    rows = street(log, start, ticks[-(END + 1 - start):])
    return Trace(steps, wind, rows)


def compare_steps(original, resumed, tick):
    require(original.rows[PULSE]["tick"] == tick, "Checkpoint did not finish on the pulse")
    expected = original.rows[PULSE + 1:]
    require(len(resumed.steps) == len(expected), "Unexpected number of restart steps")
    offset = original.steps[-len(expected) - 1][0]
    schedule = [(update - offset, t) for update, t in original.steps if t > tick]
    require(schedule == resumed.steps, "Fire dispatch timing changed after reload")
    require(all(resumed.wind[t] == original.wind[t] for _, t in schedule), "Wind changed after reload")
    for old, new in zip(expected, resumed.rows, strict=True):
        changed = sorted(key for key in old.keys() | new.keys() if old.get(key) != new.get(key))
        require(not changed, f"Fire step {old['tick']} changed after reload: {changed}")
    require(resumed.rows[0]["power"] and not resumed.rows[-1]["power"], "Expected the fan to run and then stop")


def cell_risk(cell, air):
    """Ordinary WalkHazards crossing, with smoke winning ties inside a cell."""
    heat = 4 * (cell >> 13) + ((cell >> 4) & 15)
    smoke = (air >> 3) & 7
    fumes = 2 if smoke >= 3 else 0
    if smoke and ((air >> 6) & 7):
        fumes = 3
    return max(heat, fumes), fumes > 0 and fumes >= heat


def saved_street(field, row):
    """Match FanWatch.RecordStreet to the day 216 warehouse field at a save."""
    require(field.tick == row["tick"], "Wrong saved street tick")

    def index(x, y, z):
        return x + 128 * (y + 128 * z)

    source = index(*row["source"])
    cell = field.cells[source]
    fire = (cell & 15, cell >> 13, (cell >> 10) & 3, (cell >> 4) & 15, (field.air[source] >> 3) & 7)
    require(fire == tuple(row[key] for key in ("fuel", "burning", "water", "heat", "gas")),
            "Saved warehouse fire differs from the observation")

    for slot in range(row["reach"]):
        air = field.air[index(70, 57 + slot, 17)]
        smoke = (air >> 3) & 7
        require(smoke == ((row["levels"] >> (3 * slot)) & 7) and
                (not smoke or ((air >> 6) & 7) == row["grade"]), f"Wrong saved plume at fan slot {slot}")

    require(sensor_peaks(field.air) == (row["smoke"], row["taint"]),
            "Saved field differs from the sensor readings")

    def risk(i):
        return cell_risk(field.cells[i], field.air[i])

    sites = [(x, 58) for x in range(69, 73)] + [(70, 59), (70, 60)]
    hazards = []
    for x, y in sites:
        foot, head = risk(index(x, y, 16)), risk(index(x, y, 17))
        hazards.append(head if head[0] > foot[0] else foot)
    require([value for value, _ in hazards] == row["road"] + row["outlet"], "Saved street or outlet risk differs")
    smoky = sum(fumes for _, fumes in hazards)
    hot = sum(value >= 2 and not fumes for value, fumes in hazards)
    require((hot, smoky) == (row["hot"], row["smoky"]), "Wrong saved crossing hazard causes")


@dataclass(frozen=True)
class Work:
    dam: str
    delivered: int
    build_hours: float
    in_transit: int
    progress: float
    science: int


def saved_work(singletons, entities, machine):
    site = at(entities, "Dam.IronTeeth", 69, 57, 16)
    goods = stock(site)
    moving = logs_in_transit(entities, site)
    require(goods.keys() == {"Log"} and goods["Log"] > 0 and moving > 0,
            "Expected delivered logs and a loaded trip to the dam")
    hours = site["Components"]["ConstructionSite"]["BuildTimeProgressInHours"]
    parts = entities[machine]["Components"]
    cycle = parts["Manufactory"]
    require(not parts.get("PausableBuilding", {}).get("Paused") and cycle.get("IngredientsConsumed") and
            0 < cycle.get("ProductionProgress", 0) < 1, "Expected an active Numbercruncher cycle")
    return Work(site["Id"], goods["Log"], hours, moving, cycle["ProductionProgress"],
                singletons["ScienceService"]["SciencePoints"])


def compare_work(pulse, original, resumed):
    require(pulse.dam == original.dam and pulse.delivered < original.delivered and
            0 < pulse.build_hours < original.build_hours, "Expected continued deliveries and work on the same dam")
    # In this short replay the cycle rolls over before the pulse, then advances until sample 30.
    require(pulse.progress < original.progress, "Expected Numbercruncher progress after the pulse")
    require(original == resumed, f"Settlement work changed after reload: {original} vs {resumed}")


def closing(path, crew, final, sensor):
    singletons, entities = read_save(path)
    drive = street_drive(entities, wired=True)
    require((drive.credit, drive.crew) == (final, crew), "Fan credit or wheel crew changed")
    require(check_wire(entities, True) == sensor, "Air Quality Sensor changed on reload")
    work = saved_work(singletons, entities, drive.machine)
    # Reading has verified the WF2 header and OWNED record. A restart of
    # this short interval keeps the same physical owners and pending inputs.
    return work, singletons["WildfireRuntime"]["Snapshot"].splitlines()[1], drive.equipment


def compare(base, restart):
    # The original December replay used auto-fire plus the same pulse checkpoint.
    require((base / "fan").read_text() in ("pulse-fire", "auto-fire") and
            (restart / "fan").read_text() == "reload-fire", "Wrong warehouse trials")
    for name in ("player-package.json", "steam-build.json"):
        require((base / name).read_bytes() == (restart / name).read_bytes(), f"Different {name}")
    pulse = base / "pulse.timber"
    require(digest(pulse) == digest(restart / "copy" / (restart.name + ".timber")), "Wrong restart copy")
    audit(base, base / "copy" / (base.name + ".timber"))
    original = trace(base, 0)
    resumed = trace(restart, PULSE + 1)
    row = original.rows[PULSE]
    singletons, entities = read_save(pulse)
    drive = street_drive(entities, wired=True)
    before = saved_work(singletons, entities, drive.machine)
    require(row["burning"] and row["signal"] and 0 < row["power"] < 1000 and drive.credit == row["credit"] > 0,
            "Expected an active fire and fractional fan work at the checkpoint")
    sensor = check_wire(entities, True, smoke=row["smoke"], contamination=row["taint"])
    require(f"FAN start credit={drive.credit} " in (restart / "game.log").read_text(), "Credit missing on load")
    checkpoint = Reading(pulse, 128)
    saved_street(checkpoint, row)
    compare_steps(original, resumed, checkpoint.tick)
    paths = [folder / "after.timber" for folder in (base, restart)]
    left, right = (Reading(path, 128) for path in paths)
    check_elapsed(checkpoint, right, resumed.steps)
    require(left.seed == right.seed == checkpoint.seed, "Fire seed changed across the fan checkpoint")
    require(left.tick == right.tick == original.rows[-1]["tick"] and
            (left.time, left.phase, left.cells, left.air) == (right.time, right.phase, right.cells, right.air),
            "Final clock or fire fields changed")
    saved_street(left, original.rows[-1])
    final = original.rows[-1]["credit"]
    (work, material, left_shaft), (other, restored, right_shaft) = (closing(path, drive.crew, final, sensor) for path in paths)
    require(left_shaft == right_shaft == drive.equipment, "Shared shaft equipment changed on reload")
    require(material == restored, "Saved material state changed after reload")
    compare_work(before, work, other)
    return dict(steps=len(resumed.steps), startCredit=drive.credit, finalCredit=final,
                delivered=work.delivered, progress=work.progress)


if __name__ == "__main__":
    trial, source = map(Path, sys.argv[1:])
    print("Fan reload verified", compare(source.parent, trial))
