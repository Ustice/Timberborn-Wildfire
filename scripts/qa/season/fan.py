"""Check power, dose, crossing windows and observed street traffic in native fan trials."""
import hashlib
import json
import re
from pathlib import Path
import sys
from zipfile import ZipFile

from check import require
from deck import at
from district_weather import match_plume_wind
from mill import stock
from rebuild import world
from traffic import audit as audit_traffic, logs_in_transit, require_paths, street_exposure, street_passages, windows


def saved_drive(path, *, stopped=False, wheel_paused=None, near=False):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    wheel, = (e for e in world["Entities"] if e["Template"] == "LargePowerWheel.IronTeeth")
    fans = [e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.SmokeFan.IronTeeth"]
    if near:
        fan, parked = sorted(fans, key=lambda f: f["BlockObject"]["Coordinates"]["X"])
        for unit, x in [(fan, 69), (parked, 70)]:
            require(unit["BlockObject"]["Coordinates"] == dict(X=x, Y=56, Z=16), "Fan moved")
        require(parked.get("PausableBuilding", {}).get("Paused") is True, "Original fan should be paused")
    else:
        fan, = fans
    require(fan.get("PausableBuilding", {}).get("Paused", False) is stopped, "Wrong saved fan state")
    paused = wheel["Components"].get("PausableBuilding", {}).get("Paused", False)
    require(paused is bool(wheel_paused), "Wrong saved wheel state")
    crew = set()
    if wheel_paused is not None:
        require(any(e["Template"] == "Numbercruncher.IronTeeth" for e in world["Entities"]), "Missing power load")
    else:
        require_paths(world["Entities"], [(69, 58, 16), (70, 58, 16), (71, 58, 16), (72, 58, 16),
                                          (70, 59, 16), (70, 60, 16)])
        crew = {e["Id"] for e in world["Entities"]
                if e["Components"].get("Worker", {}).get("Workplace") == wheel["Id"]}
        require(crew, "Wheel is unstaffed")
    result = fan["Wildfire.SmokeFan"]["Fraction"]
    require(0 <= result < 1000, "Invalid fan fraction")
    return result, crew


def warehouse_fire(rows):
    require([r["fire"] for r in rows] == list(range(31)), "Missing warehouse reading")
    require(rows[0]["fuel"] > 0 and not rows[0]["burning"] and not rows[0]["gas"], "Expected an intact unlit warehouse")
    require(any(r["burning"] for r in rows) and rows[-1]["fuel"] < rows[0]["fuel"], "Warehouse did not burn")
    require(rows[1]["water"] == 0 and rows[1]["heat"] == 15 and any(r["gas"] for r in rows),
            "Expected a dry ignition that produces smoke")
    require(all(0 <= r["hot"] <= 6 and 0 <= r["smoky"] <= 6 - r["hot"] for r in rows), "Impossible heat count")
    return dict(burning=sum(bool(r["burning"]) for r in rows), heatSamples=sum(r["hot"] for r in rows),
                smokeSamples=sum(r["smoky"] for r in rows))


def score(samples, powered, grade, *, wide=False, shaft=None, fire_lane=None):
    require(len(samples) == 31, "Incomplete fan trace")
    reach = samples[0]["reach"]
    fire = fire_lane is not None
    max_risk = 7 * 4 + 15 if fire else 3  # WalkHazards includes flame and heat on a burning street.
    require((reach == 3 if fire_lane == 69 else 4 <= reach <= 7), "Unexpected fan reach at crossing")
    for i, s in enumerate(samples):
        require(s["sample"] == i and s["revision"] == samples[0]["revision"] + i and
                s["tick"] == samples[0]["tick"] + i, "Skipped fire step")
        require(s["reach"] == reach and s["grade"] == grade, "Outlet or smoke grade changed")
        require(s.get("source") == ([68, 58, 16] if fire else [68, 58, 17]), "Wrong upwind source")
        require(s.get("radius", 0) == int(wide), "Wrong source width")
        inject = (i < 22 and i % 2 == 0) if wide else (i < 30 and i % 5 == 0)
        if shaft is not None:
            inject = i % 16 in (0, 2, 4, 6)
        require(s["emitted"] == (5 if inject and not fire else 0), "Unequal smoke dose")
        expected = shaft[i] if shaft is not None else (1000 if powered else 0)
        require(s["power"] == expected, "Fan did not hold the requested power")
        require(0 <= s["near"] <= 14 and 0 <= s["downstream"] <= 7 * (reach - 2), "Impossible smoke reading")
        require(len(s["outlet"]) == 2 and all(0 <= v <= max_risk for v in s["outlet"]), "Invalid outlet risk")
        require(len(s["road"]) == 4 and all(0 <= v <= max_risk for v in s["road"]), "Invalid path readings")
    require(any(s["angle"] > 0 for s in samples) == powered, "Rotor does not follow shaft power")
    near = sum(s["near"] for s in samples)
    require(near > 0 or fire and any(s["downstream"] for s in samples), "No plume reached the fan")
    road = [s["road"] for s in samples]
    # The wheel entrance is at (72,58). The district approaches from
    # (70,60), passing the outlet before turning east at the crossing.
    wheel = [s["outlet"][::-1] + s["road"][1:] for s in samples]
    require(max(road[0]) < 2 and max(wheel[0]) < 2, "Street unsafe before injection")
    return dict(blocked=sum(max(row) >= 2 for row in road),
                outlet=sum(max(s["outlet"]) >= 2 for s in samples),
                reach=reach, near=near, downstream=sum(s["downstream"] for s in samples),
                east=windows(road, 1), west=windows(road, -1),
                toWheel=windows(wheel, 1), fromWheel=windows(wheel, -1))


def records(log, first="sample"):
    for line in log.splitlines():
        if line.startswith(f"FAN {first}="):
            fields = dict(pair.split("=") for pair in line.split()[1:])
            yield {k: list(map(int, v.split(","))) if k in ("road", "outlet", "source") else int(v) for k, v in fields.items()}


FIRE_CIRCUITS = {"auto-fire", "high-fire", "fixed-fire", "pulse-fire"}


def check_wire(entities, connected, taint=False, threshold=3, *, smoke=0):
    sensor = at(entities, "Wildfire.AirQualitySensor.IronTeeth", 71, 59, 16)
    data = sensor["Components"]["Wildfire.AirQualitySensor"]
    expected = ("Contamination", 1) if taint else ("Smoke", threshold)
    require((data["Metric"], data["Threshold"]) == expected and data["Mode"] == "GreaterOrEqual",
            "Unexpected Air Quality Sensor settings")
    fan = at(entities, "Wildfire.SmokeFan.IronTeeth", 70, 56, 16)
    source = fan["Components"].get("Automatable", {}).get("Input")
    require(source == (sensor["Id"] if connected else None), "Wrong fan input")
    state = "On" if smoke >= threshold else "Off"
    require(data["Smoke"] == smoke and sensor["Components"]["Automator"]["State"] == state,
            "Unexpected saved smoke or automation signal")


def circuit(rows, automatic, final, *, taint=False, fire_threshold=None):
    require(len(rows) == 31, "Incomplete circuit")
    shaft = []
    for i, row in enumerate(rows):
        if taint:
            require(row.get("taint") == (5 if row["smoke"] else 0), "Missing or mixed contamination")
        active = row["taint"] >= 1 if taint else row["smoke"] >= (fire_threshold or 3)
        require(row["circuit"] == i and 0 <= row["smoke"] <= 7 and row["signal"] == int(active),
                "Invalid sensor output")
        supply, demand, load = row["supply"], row["demand"], row["input"]
        require(0 < supply < 500 and load in (0, 50) and demand == 500 + load, "Wrong circuit load")
        require(0 <= row["credit"] < 1000, "Invalid circuit credit")
        shaft.append(round(1000 * supply / demand) if load else 0)
    require(rows[-1]["credit"] == final, "Circuit credit lost on save")
    if fire_threshold is not None:
        # A single warehouse fire can sustain smoke across the whole middle
        # of the run. The two-pulse timing test below only fits injected smoke.
        require(all(row["taint"] == 0 for row in rows), "Unexpected contamination")
        require(any(r["smoke"] for r in rows), "Warehouse smoke missed the sensor")
        signal = [r["signal"] for r in rows]
        require(not signal[0] and not signal[-1] and any(signal) == (fire_threshold < 7),
                "Missing warehouse control or unexpected high-threshold activation")
        require(all(bool(power) == (not automatic or bool(on)) for power, on in zip(shaft, signal)),
                "Warehouse supply did not follow the sensor setting")
        return shaft

    def cycles(values):
        return not values[0] and any(values[1:12]) and not values[16] and any(values[17:28]) and not values[-1]

    require(cycles([r["signal"] for r in rows]), "Missing smoke transition")
    if automatic:
        require(cycles(shaft), "Expected automatic start and stop for each plume")
    else:
        require(all(shaft), "Fixed fan stopped")
    return shaft


def check_strokes(samples, circuit_rows, initial):
    """Reconstruct the shared wheel's fractional work from the street before each step."""
    require(circuit_rows[0]["credit"] == initial, "Fan credit changed before the first challenge")
    credit = initial
    for i in range(1, len(samples)):
        before = samples[i - 1]
        power = samples[i]["power"]
        if power and (before["near"] or before["downstream"]):
            # These single-grade plumes arrive at the first two cells.
            # With fewer than seven bands in the whole downstream span,
            # even its first cell has room. A blocked outlet would need
            # individual cell readings to establish whether work was due.
            require(before["near"] and before["downstream"] < 7, f"Cannot confirm an open fan stroke at sample {i}")
            credit = (credit + 2 * power) % 1000
        require(circuit_rows[i]["credit"] == credit, f"Wrong fan credit at sample {i}")


def audit(trial, source):
    mode = (trial / "fan").read_text()
    log = (trial / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    if mode == "blocked":
        require("FAN blocked power=1000 warning=True" in log.splitlines(), "No warning under load")
    if mode in ("wheel", "blocked"):
        require(re.search(r"^FAN paid step=\d+ power=1000 input=50 reach=[4-7]$", log, re.MULTILINE),
                "Expected 50 HP on a working shaft with a clear outlet")
        require((trial / "fan.png").is_file(), "Missing live fan view")
        credit, _ = saved_drive(trial / "ready.timber")
        return dict(fraction=credit)
    if mode in ("builders", "wire"):
        ready = trial / "ready.timber"
        _, entities = world(ready)
        if mode == "builders":
            require(saved_drive(source) == saved_drive(ready), "Wheel staffing or power credit changed")
        else:
            check_wire(entities, True)
            require(saved_drive(ready, wheel_paused=False)[0] == 0, "Unexpected starting credit")
        site = at(entities, "Dam.IronTeeth", 69, 57, 16)
        moving = logs_in_transit(entities, site)
        require(moving and not stock(site) and "ConstructionSite" in site["Components"], "Expected first log trip")
        return dict(inTransit=moving)
    if mode in ("share", "resume"):
        resume = mode == "resume"
        shared = re.findall(r"^FAN shared supply=(\d+) demand=(\d+) fan=(\d+) load=(\d+) power=(\d+) "
                            r"before=(\d+) after=(\d+)$", log, re.M)
        require(len(shared) == 1, "Expected one shared stroke")
        supply, demand, fan, load, power, before, after = map(int, shared[0])
        require(0 < supply < demand and fan == 50 and load == 500 and demand == fan + load,
                "Expected the fan and Numbercruncher on one overloaded wheel")
        require(power == round(supply * 1000 / demand), "Wrong share of power")
        partial = 2 * power % 1000
        initial = saved_drive(source, wheel_paused=True)[0] if resume else 0
        require(partial and (not resume or initial), "Missing partial stroke")
        require(before == initial and f"FAN start credit={initial} " in log, "Fraction not restored")
        final, _ = saved_drive(trial / ("after.timber" if resume else "partial.timber"), wheel_paused=not resume)
        require(final == after == (initial + partial) % 1000, "Unexpected stroke after load")
        held = f"FAN held=4 credit={initial if resume else final} power=0"
        require(log.count(held) == log.count("FAN shared ") == 1 and (log.index(held) < log.index("FAN shared ")) == resume,
                "Expected one shared stroke and four stopped steps in order")
        return dict(before=initial, after=final)
    wired = mode in FIRE_CIRCUITS or mode in ("auto-wide", "taint-wide", "fixed-wide")
    automatic = mode not in ("fixed-wide", "fixed-fire")
    threshold = 7 if mode == "high-fire" else 3
    fire_lane = {"run-near": 69, "stop-near": 69, "run-fire": 70, "stop-fire": 70}.get(mode)
    if mode in FIRE_CIRCUITS:
        fire_lane = 70
    fire = fire_lane is not None
    require(wired or fire or mode in ("run", "stop", "run-clean", "stop-clean", "run-wide", "stop-wide"), "Unknown fan treatment")
    initial, crew = saved_drive(source)
    require(f"FAN start credit={initial} " in log, "Fraction not restored")
    powered = wired or mode.startswith("run")
    final, assigned = saved_drive(trial / "after.timber", stopped=not powered, near=fire_lane == 69)
    require(assigned == crew, "Wheel crew changed")
    shaft = None
    if wired:
        circuit_rows = list(records(log, "circuit"))
        shaft = circuit(circuit_rows, automatic, final, taint=mode == "taint-wide",
                        fire_threshold=threshold if fire else None)
    else:
        require(final == initial, "Unexpected fractional change at constant full or zero power")
    grade = 0 if fire or mode.endswith("-clean") else 5
    wide = mode.endswith("-wide")
    samples = list(records(log))
    result = score(samples, any(shaft) if wired else powered, grade, wide=wide, shaft=shaft, fire_lane=fire_lane)
    if fire:
        source_rows = list(records(log, "fire"))
        result.update(warehouse_fire(source_rows))
        for r, s in zip(source_rows, samples):
            require(r["hot"] + r["smoky"] == sum(v >= 2 for v in s["road"] + s["outlet"]),
                    "Hazard causes disagree with the crossing")
    if wired:
        check_strokes(samples, circuit_rows, initial)
        result["powered"] = sum(bool(p) for p in shaft)
        result["offDuringHazard"] = sum(not p and max(s["road"]) >= 2 for p, s in zip(shaft, samples))
    _, opening = world(source)
    if any(e["Template"] == "Dam.IronTeeth" and e["Components"]["BlockObject"]["Coordinates"] ==
           {"X": 69, "Y": 57, "Z": 16} for e in opening.values()):
        site = at(opening, "Dam.IronTeeth", 69, 57, 16)
        _, end = world(trial / "after.timber")
        if wired:
            check_wire(opening, True)
            check_wire(end, automatic, taint=mode == "taint-wide", threshold=threshold)
            if fire:
                require(len(crew) == 4, "Missing wheel workers")
                machine, = (e for e in end.values() if e["Template"] == "Numbercruncher.IronTeeth")
                result["productionProgress"] = machine["Components"]["Manufactory"].get("ProductionProgress", 0)
                with ZipFile(trial / "after.timber") as save:
                    singletons = json.loads(save.read("world.json"))["Singletons"]
                result["clock"] = singletons["DayNightCycle"]
                result["science"] = singletons["ScienceService"]["SciencePoints"]
        result["inTransit"] = logs_in_transit(opening, site)
        result["delivered"] = stock(end[site["Id"]]).get("Log", 0)
        require(result["inTransit"] and not stock(site), "Expected first log trip")
    if wide or fire:
        require("inTransit" in result and (trial / "traffic").is_file(), "Missing builders or traffic")
    return result


FAN_ROAD = tuple(f"{x},58,16" for x in range(69, 73))
FAN_OUTLET = ("70,59,16", "70,60,16")


def passages(lines, ticks):
    require(len(ticks) == 31, "Missing fan ticks")
    return street_passages(lines, ticks, FAN_ROAD, FAN_OUTLET)


def compare(first, second):
    package = json.loads((first / "player-package.json").read_text())
    require(package and package == json.loads((second / "player-package.json").read_text()),
            "Different player packages")
    require((first / "steam-build.json").read_bytes() == (second / "steam-build.json").read_bytes(),
            "Different game builds")
    traces = {(p/"traffic").read_text() if (p/"traffic").exists() else None for p in (first, second)}
    require(len(traces) == 1, "Different traffic instrumentation")
    results, sources = {}, set()
    for trial in (first, second):
        source = trial / "copy" / (trial.name + ".timber")
        sources.add(hashlib.sha256(source.read_bytes()).digest())
        mode = (trial / "fan").read_text()
        results[mode] = audit(trial, source)
    require(len(sources) == 1, "Different starting settlements")
    require(set(results) in ({"run", "stop"}, {"run-clean", "stop-clean"}, {"run-wide", "stop-wide"}, {"run-fire", "stop-fire"}, {"run-near", "stop-near"},
                             {"auto-wide", "fixed-wide"}, {"taint-wide", "fixed-wide"},
                             {"auto-fire", "fixed-fire"}, {"auto-fire", "high-fire"}),
            "Expected matching on/off trials")
    ticks = match_plume_wind(first, second, minimum_ticks=31)[-31:]
    require(len({r["reach"] for r in results.values()}) == 1, "Different outlet distances")
    control = next(r for mode, r in results.items()
                   if mode.startswith("stop") or mode in ("fixed-wide", "fixed-fire", "high-fire"))
    if "auto-fire" in results:
        require(results["auto-fire"]["clock"] == control["clock"],
                "Different production time")
    if "fixed-wide" in results or "auto-fire" in results:
        supplies = [[r["supply"] for r in records((p/"game.log").read_text(), "circuit")] for p in (first, second)]
        require(supplies[0] == supplies[1], "Different wheel supply")
    if {"stop-fire", "stop-near", "auto-fire"} & results.keys():
        require(control["blocked"] + control["outlet"] > 0, "No hazard on either branch")
        histories = [list(records((p/"game.log").read_text(), "fire")) for p in (first, second)]
        fields = ("burning", "fuel", "water", "heat", "gas")
        require(all(a[key] == b[key] for a, b in zip(*histories) for key in fields),
                "Different source burn histories")
    else:
        require(control["blocked"] > 0, "No baseline crossing hazard")
    for trial in (first, second):
        samples = list(records((trial/"game.log").read_text()))
        require(ticks == [s["tick"] for s in samples], "Wrong sampling window")
        if None not in traces:
            result = results[(trial/"fan").read_text()]
            lines = audit_traffic(trial)
            result["observed"] = passages(lines, ticks)
            result["entries"], result["exposure"] = street_exposure(
                lines, ticks, FAN_ROAD, [s["road"] for s in samples])
            result["outletEntries"], result["outletExposure"] = street_exposure(
                lines, ticks, FAN_OUTLET, [s["outlet"] for s in samples])
    if {"stop-wide", "fixed-wide", "stop-fire", "stop-near", "auto-fire"} & results.keys():
        for result in results.values():
            traffic = result["observed"]
            require(traffic["roadSamples"] and traffic["outletSamples"], "Builders missed the crossing")
    if "stop-wide" in results:
        require(control["observed"]["roadExposed"] > 0, "No baseline street exposure")
    return results


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        print(compare(Path(sys.argv[2]), Path(sys.argv[3])))
    else:
        print("FAN verified", audit(Path(sys.argv[1]), Path(sys.argv[2])))
