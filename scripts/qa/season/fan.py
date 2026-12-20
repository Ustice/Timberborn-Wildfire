"""Check power, input dose, and potential crossing windows in native fan trials."""
import hashlib
import json
import re
from pathlib import Path
import sys
from zipfile import ZipFile


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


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


def windows(rows, direction):
    """Probe one path tile per fire step. This does not measure actual trips."""
    travel = range(4) if direction == 1 else range(3, -1, -1)
    return sum(all(rows[t + dt][tile] < 2 for dt, tile in enumerate(travel))
               for t in range(1, len(rows) - 3))


def score(samples, powered, grade):
    require(len(samples) == 31, "Incomplete fan trace")
    reach = samples[0]["reach"]
    require(4 <= reach <= 7, "Fan stops before the crossing")
    for i, s in enumerate(samples):
        require(s["sample"] == i and s["revision"] == samples[0]["revision"] + i, "Skipped fire step")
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
        initial = fraction(source, paused=True) if resume else 0
        require(initial == (924 if resume else 0), "Missing partial stroke")
        require(f"FAN start credit={initial} " in log, "Fraction not restored")
        final = fraction(trial / ("after.timber" if resume else "partial.timber"), paused=not resume)
        require(final == (initial + 924) % 1000, "Unexpected stroke after load")
        held = "FAN held=4 credit=924 power=0"
        shared = f"FAN shared supply=300 demand=650 power=462 before={initial} after={final}"
        require(log.count(held) == log.count(shared) == 1 and (log.index(held) < log.index(shared)) == resume,
                "Expected one shared stroke and four stopped steps in order")
        return dict(before=initial, after=final)
    require(mode in ("run", "stop", "run-clean", "stop-clean"), "Unknown fan treatment")
    initial = fraction(source)
    require(f"FAN start credit={initial} " in log, "Fraction not restored")
    require(fraction(trial / "after.timber") == initial, "Unexpected fractional change at constant full or zero power")
    powered = mode.startswith("run")
    grade = 0 if mode.endswith("-clean") else 5
    return score(list(records(log)), powered, grade)


def compare(first, second):
    package = json.loads((first / "player-package.json").read_text())
    require(package and package == json.loads((second / "player-package.json").read_text()),
            "Different player packages")
    results, sources = {}, set()
    for trial in (first, second):
        source = trial / "copy" / (trial.name + ".timber")
        sources.add(hashlib.sha256(source.read_bytes()).digest())
        mode = (trial / "fan").read_text()
        results[mode] = audit(trial, source)
    require(len(sources) == 1, "Different starting settlements")
    require(set(results) in ({"run", "stop"}, {"run-clean", "stop-clean"}), "Expected matching on/off trials")
    require(len({r["reach"] for r in results.values()}) == 1, "Different outlet distances")
    control = next(r for mode, r in results.items() if mode.startswith("stop"))
    require(control["blocked"] > 0, "No baseline crossing hazard")
    return results


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        print(compare(Path(sys.argv[2]), Path(sys.argv[3])))
    else:
        print("FAN verified", audit(Path(sys.argv[1]), Path(sys.argv[2])))
