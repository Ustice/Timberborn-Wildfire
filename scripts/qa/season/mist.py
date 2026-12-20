"""Check native payment and cloud lifetime independently from the live observer."""
import json
import sys
import re
from pathlib import Path
from zipfile import ZipFile

from check import check_archive, check_package, digest, player_steps, require
from district_weather import match_plume_wind
from traffic import audit as audit_traffic, require_paths, street_passages, windows


STEPS = 24
DOSES = {0: 3, 2: 3, 4: 3, 6: 2, 8: 2, 10: 2}


def tower_state(path, *, through_road=False):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    if through_road:
        require_paths(world["Entities"], ((x, 27, 3) for x in range(19, 29)))
    tower, = (e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.MistTower.Folktails")
    stock = tower["Inventory:Wildfire.MistWater"]["Storage"]["Goods"]
    water = sum(item["Amount"] for item in stock if item["Good"] == "Water")
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


def repeated(log, budget, completed):
    samples = [dict(item.split("=") for item in line.split()[1:])
               for line in log.splitlines() if line.startswith("MIST sample=")]
    require(len(samples) == STEPS + 1, "Expected an opening reading and 24 fire steps")
    require("MIST line=(28, 27, 3) along=(-1, 0, 0)" in log, "Wrong crossing")
    require("dose" in samples[0], "Older trials reset smoke density instead of adding equal doses")
    mask = int(samples[0]["dose"])
    require(0 < mask < 1 << 30, "Missing plume")
    road, ash, water = [], [], []
    total = 0
    for i, s in enumerate(samples):
        require(int(s["sample"]) == i and int(s["revision"]) == int(samples[0]["revision"]) + i,
                "Skipped step")
        require(int(s["completed"]) == completed - STEPS + i, "Mist reading outside the final 24 fire steps")
        require(s["present"] == "True", "Operator left the tower")
        require(int(s.get("bands", -1)) == DOSES.get(i, 0), "Unequal smoke bands")
        require(int(s["dose"]) == (mask if i in DOSES else 0), "Unequal smoke dose")
        risks = list(map(int, s["road"].split(",")))
        require(len(risks) == 6 and all(0 <= risk <= 3 for risk in risks), "Unexpected road hazard")
        road.append(risks)
        water.append(int(s["water"]))
        ash.append(int(s["ash"]))
        total += int(s["smoke"])
    require(water[0] == 3 and water[-1] == 3-budget and water == sorted(water, reverse=True),
            "Unexplained water change")
    require(total > 0 and f"MIST repeated budget={budget} massSteps={total} ash={ash[-1]} remaining={water[-1]}" in log,
            "Trace does not match observed totals")
    # The strip starts on the east side. Ambient fallout can affect both arms.
    return dict(mask=mask, water=budget, smoke=total, initial=ash[0], peak=max(ash), final=ash[-1],
                blocked=sum(max(row) >= 2 for row in road), west=windows(road, 1), east=windows(road, -1))


def audit(trial, source):
    mode = (trial / "mist").read_text()
    log = (trial/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    expected = ",".join(f"({x}, 27, 3)" for x in range(28, 22, -1))
    require(f"MIST coverage {expected}" in log.splitlines(), "Expected six visible street tiles")
    if mode in ("street", "reserve"):
        water, droplets, reserve = tower_state(trial/"paid.timber")
        require(reserve == (40 if mode == "reserve" else 0) and water == 3 and droplets >> 12 == 2,
                "Expected a single paid spray")
        return dict(water=water, droplets=droplets, reserve=reserve)
    previous, charge, reserve = tower_state(source, through_road=mode in ("reserved", "limited"))
    if mode == "reload":
        require(charge and tower_state(trial/"after.timber") == (previous, 0, reserve), "Unexpected recharge")
        return dict(water=previous, reserve=reserve)
    require(mode in ("reserved", "limited"), "Unknown mist trial")
    budget = int(mode == "limited")
    require((previous, charge) == (3, 0) and
            tower_state(trial/"final.timber", through_road=True) == (3-budget, 0, reserve),
            "Repeated spray changed reserve or overspent")
    return repeated(log, budget, len(player_steps(trial)))


def passages(lines, ticks):
    require(len(ticks) == STEPS, "Missing mist ticks")
    # The tower surveys from east to west, while traffic is in world coordinates.
    road = tuple(f"{x},27,3" for x in range(23, 29))
    return street_passages(lines, ticks, road)


def compare(left, right):
    results = {}
    baseline = None
    for trial in (left, right):
        check_archive(trial)
        package = check_package(trial, "SeasonObserver")
        source = trial/"copy"/(trial.name+".timber")
        traffic = (trial/"traffic").read_text() if (trial/"traffic").exists() else None
        identity = digest(source), digest(trial/"steam-build.json"), package, traffic
        if baseline is None:
            baseline = identity
        require(identity == baseline, "Mismatched starting colony, build or instrumentation")
        results[(trial/"mist").read_text()] = audit(trial, source)
    require(set(results) == {"limited", "reserved"}, "Expected one run with and one without water available")
    # The opening reading may be the restored field before the first dispatch.
    ticks = match_plume_wind(left, right, minimum_ticks=STEPS)[-STEPS:]
    require(len({(r["mask"], r["initial"]) for r in results.values()}) == 1, "Different plume or initial ash")
    if (left/"traffic").exists():
        for trial in (left, right):
            results[(trial/"mist").read_text()]["observed"] = passages(audit_traffic(trial), ticks)
    return results


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        print(compare(*map(Path, sys.argv[2:])))
    else:
        print("MIST verified", audit(*map(Path, sys.argv[1:])))
