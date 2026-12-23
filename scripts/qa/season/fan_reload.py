"""Compare a powered Smoke Fan through a save during the warehouse fire."""
import re
import sys
from dataclasses import dataclass
from pathlib import Path

from check import Reading, digest, player_steps, require
from deck import at
from district_weather import read_wind
from fan import audit, check_wire, records, saved_drive
from mill import stock
from rebuild import world
from traffic import audit as audit_traffic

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


def closing(path, crew, final):
    require(saved_drive(path) == (final, crew), "Fan credit or wheel crew changed")
    runtime, entities = world(path)
    check_wire(entities, True)
    machine, = (e for e in entities.values() if e["Template"] == "Numbercruncher.IronTeeth")
    progress = machine["Components"]["Manufactory"]["ProductionProgress"]
    delivered = stock(at(entities, "Dam.IronTeeth", 69, 57, 16)).get("Log", 0)
    # Reading has verified the WF2 header and OWNED record. A restart of
    # this short interval keeps the same physical owners and pending inputs.
    return (delivered, progress), runtime["Snapshot"].splitlines()[1]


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
    credit, crew = saved_drive(pulse)
    require(row["burning"] and row["signal"] and 0 < row["power"] < 1000 and credit == row["credit"] > 0,
            "Expected an active fire and fractional fan work at the checkpoint")
    _, entities = world(pulse)
    check_wire(entities, True, smoke=row["smoke"])
    require(f"FAN start credit={credit} " in (restart / "game.log").read_text(), "Credit missing on load")
    compare_steps(original, resumed, Reading(pulse, 128).tick)
    paths = [folder / "after.timber" for folder in (base, restart)]
    left, right = (Reading(path, 128) for path in paths)
    require(left.tick == right.tick == original.rows[-1]["tick"] and
            (left.time, left.phase, left.cells, left.air) == (right.time, right.phase, right.cells, right.air),
            "Final clock or fire fields changed")
    final = original.rows[-1]["credit"]
    (work, material), (other, restored) = (closing(path, crew, final) for path in paths)
    require(material == restored, "Saved material state changed after reload")
    require(work == other and work[0] > 0, "Construction or Numbercruncher progress changed")
    return dict(steps=len(resumed.steps), startCredit=credit, finalCredit=final, delivered=work[0], progress=work[1])


if __name__ == "__main__":
    trial, source = map(Path, sys.argv[1:])
    print("Fan reload verified", compare(source.parent, trial))
