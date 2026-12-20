"""Check power, dose, crossing windows and observed street traffic in native fan trials."""
import hashlib
import json
import re
from pathlib import Path
import sys
from zipfile import ZipFile

from check import require
from district_weather import match_plume_wind
from traffic import audit as audit_traffic, windows


def fraction(path, *, paused=None):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    if paused is not None:
        wheel, = (e["Components"] for e in world["Entities"] if e["Template"] == "LargePowerWheel.IronTeeth")
        require(wheel.get("PausableBuilding", {}).get("Paused", False) is paused, "Wrong saved wheel state")
        require(any(e["Template"] == "Numbercruncher.IronTeeth" for e in world["Entities"]), "Missing power load")
    fan, = (e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.SmokeFan.IronTeeth")
    result = fan["Wildfire.SmokeFan"]["Fraction"]
    require(0 <= result < 1000, "Invalid fan fraction")
    return result


def score(samples, powered, grade):
    require(len(samples) == 31, "Incomplete fan trace")
    reach = samples[0]["reach"]
    require(4 <= reach <= 7, "Fan stops before the crossing")
    for i, s in enumerate(samples):
        require(s["sample"] == i and s["revision"] == samples[0]["revision"] + i and
                s["tick"] == samples[0]["tick"] + i, "Skipped fire step")
        require(s["reach"] == reach and s["grade"] == grade, "Outlet or smoke grade changed")
        require(s["emitted"] == (5 if i < 30 and i % 5 == 0 else 0), "Unequal smoke dose")
        require(s["power"] == (1000 if powered else 0), "Wheel did not hold the requested power")
        require(0 <= s["near"] <= 14 and 0 <= s["downstream"] <= 7 * (reach - 2), "Impossible smoke reading")
        require(0 <= s["outlet"] <= 3, "Invalid outlet risk")
        require(len(s["road"]) == 4 and all(0 <= v <= 3 for v in s["road"]), "Invalid path readings")
    require(any(s["angle"] > 0 for s in samples) == powered, "Rotor does not follow shaft power")
    near = sum(s["near"] for s in samples)
    require(near > 0, "No plume reached the intake")
    road = [s["road"] for s in samples]
    require(max(road[0]) < 2 and samples[0]["outlet"] < 2, "Street unsafe before injection")
    return dict(blocked=sum(max(row) >= 2 for row in road),
                outlet=sum(s["outlet"] >= 2 for s in samples),
                reach=reach, near=near, downstream=sum(s["downstream"] for s in samples),
                east=windows(road, 1), west=windows(road, -1))


def records(log):
    for line in log.splitlines():
        if line.startswith("FAN sample="):
            fields = dict(pair.split("=") for pair in line.split()[1:])
            yield {k: list(map(int, v.split(","))) if k == "road" else int(v) for k, v in fields.items()}


def audit(trial, source):
    mode = (trial / "fan").read_text()
    log = (trial / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    if mode == "wheel":
        require(re.search(r"^FAN paid step=\d+ power=1000 input=50 reach=[4-7]$", log, re.MULTILINE),
                "Expected 50 HP on a working shaft with a clear outlet")
        require((trial / "fan.png").is_file(), "Missing live fan view")
        return dict(fraction=fraction(trial / "ready.timber"))
    if mode in ("share", "resume"):
        resume = mode == "resume"
        shared = re.findall(r"^FAN shared supply=(\d+) demand=(\d+) fan=(\d+) load=(\d+) power=(\d+) "
                            r"before=(\d+) after=(\d+)$", log, re.M)
        require(len(shared) == 1, "Expected one shared stroke")
        supply, demand, fan, load, power, before, after = map(int, shared[0])
        require(supply == 300 and fan == 50 and demand == fan + load and demand > supply,
                "Expected the fan and Numbercruncher on one overloaded wheel")
        require(power == round(supply * 1000 / demand), "Wrong share of power")
        partial = 2 * power % 1000
        initial = fraction(source, paused=True) if resume else 0
        require(partial and initial == (partial if resume else 0), "Missing partial stroke")
        require(before == initial and f"FAN start credit={initial} " in log, "Fraction not restored")
        final = fraction(trial / ("after.timber" if resume else "partial.timber"), paused=not resume)
        require(final == after == (initial + partial) % 1000, "Unexpected stroke after load")
        held = f"FAN held=4 credit={partial} power=0"
        require(log.count(held) == log.count("FAN shared ") == 1 and (log.index(held) < log.index("FAN shared ")) == resume,
                "Expected one shared stroke and four stopped steps in order")
        return dict(before=initial, after=final)
    require(mode in ("run", "stop", "run-clean", "stop-clean"), "Unknown fan treatment")
    initial = fraction(source)
    require(f"FAN start credit={initial} " in log, "Fraction not restored")
    require(fraction(trial / "after.timber") == initial, "Unexpected fractional change at constant full or zero power")
    powered = mode.startswith("run")
    grade = 0 if mode.endswith("-clean") else 5
    return score(list(records(log)), powered, grade)


def passages(lines, ticks):
    """Lower bound on full traversals during dosing, using validated traffic rows."""
    require(len(ticks) == 31 and ticks == list(range(ticks[0], ticks[0]+31)), "Missing fan ticks")
    road = tuple(f"{x},58,16" for x in range(69, 73))
    outlet = {"70,59,16", "70,60,16"}
    result = dict(east=0, west=0, roadSamples=0, roadExposed=0, outletSamples=0, outletExposed=0)
    seen = set()
    paths = {}
    for line in lines:
        tick, actor, tile, site, *_ = line.split("\t")
        if not ticks[0] <= int(tick) <= ticks[-1]:
            continue
        seen.add(int(tick))
        smoke = site in ("Smoke", "TaintedSmoke")
        if tile in outlet:
            result["outletSamples"] += 1
            result["outletExposed"] += smoke
        if tile not in road:
            paths.pop(actor, None)
            continue
        result["roadSamples"] += 1
        result["roadExposed"] += smoke
        path = paths.get(actor, ())
        if path and path[-1] == tile:
            continue
        path = paths[actor] = (*path[-3:], tile)
        if path == road:
            result["east"] += 1
        elif path == road[::-1]:
            result["west"] += 1
    require(seen == set(ticks), "Traffic missing during dosing")
    return result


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
    require(set(results) in ({"run", "stop"}, {"run-clean", "stop-clean"}), "Expected matching on/off trials")
    ticks = match_plume_wind(first, second, minimum_ticks=31)[-31:]
    require(len({r["reach"] for r in results.values()}) == 1, "Different outlet distances")
    control = next(r for mode, r in results.items() if mode.startswith("stop"))
    require(control["blocked"] > 0, "No baseline crossing hazard")
    for trial in (first, second):
        require(ticks == [s["tick"] for s in records((trial/"game.log").read_text())], "Wrong sampling window")
        if None not in traces:
            results[(trial/"fan").read_text()]["observed"] = passages(audit_traffic(trial), ticks)
    return results


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        print(compare(Path(sys.argv[2]), Path(sys.argv[3])))
    else:
        print("FAN verified", audit(Path(sys.argv[1]), Path(sys.argv[2])))
