"""Check native payment and cloud lifetime independently from the live observer."""
import sys
import re
from pathlib import Path

from check import check_archive, check_package, digest, player_steps, require
from deck import at
from district_weather import match_plume_wind
from mill import stock
from rebuild import world
from traffic import audit as audit_traffic, logs_in_transit, require_paths, street_passages, windows


STEPS = 24
CIRCUIT_STEPS = 32
DOSES = {0: 3, 2: 3, 4: 3, 6: 2, 8: 2, 10: 2}
BUDGETS = {"reserved": 0, "limited": 1, "open": 3}
CIRCUITS = {"manual", "automatic"}
TWO_PLUMES = dict.fromkeys((0, 2, 4, 12, 14, 16), 3)


def tower_state(path, *, through_road=False):
    _, entities = world(path)
    if through_road:
        require_paths(entities.values(), ((x, 27, 3) for x in range(19, 29)))
    building, = (e for e in entities.values() if e["Template"] == "Wildfire.MistTower.Folktails")
    water = stock(building, "Wildfire.MistWater").get("Water", 0)
    tower = building["Components"]
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


def repeated(log, budget, completed, *, circuit=None):
    count = CIRCUIT_STEPS if circuit else STEPS
    samples = [dict(item.split("=") for item in line.split()[1:])
               for line in log.splitlines() if line.startswith("MIST sample=")]
    require(len(samples) == count + 1, f"Expected an opening reading and {count} fire steps")
    require("MIST line=(28, 27, 3) along=(-1, 0, 0)" in log, "Wrong crossing")
    require("dose" in samples[0], "Older trials reset smoke density instead of adding equal doses")
    mask = int(samples[0]["dose"])
    require(0 < mask < 1 << 30, "Missing plume")
    road, ash = [], []
    water, steps = 3, 0
    total = 0
    doses = TWO_PLUMES if circuit else DOSES
    present, sprays = [], []
    for i, s in enumerate(samples):
        require(int(s["sample"]) == i and int(s["revision"]) == int(samples[0]["revision"]) + i,
                "Skipped step")
        require(int(s["completed"]) == completed - count + i, f"Mist reading outside the final {count} fire steps")
        require(s["present"] in ("True", "False"), "Invalid staffing")
        present.append(s["present"] == "True")
        require(present[-1] or circuit == "automatic", "Operator left the tower")
        require(int(s.get("bands", -1)) == doses.get(i, 0), "Unequal smoke bands")
        require(int(s["dose"]) == (mask if i in doses else 0), "Unequal smoke dose")
        risks = list(map(int, s["road"].split(",")))
        require(len(risks) == 6 and all(0 <= risk <= 3 for risk in risks), "Unexpected road hazard")
        road.append(risks)
        # Only the first step of each three-step spray spends water.
        remaining = int(s["state"]) >> 12
        require(i > 0 or not remaining, "Unexpected opening spray")
        if remaining == 2 and not steps:
            require(present[-1] or present[-2], "Unstaffed spray")
            water -= 1
            sprays.append(i)
        else:
            require(remaining == max(0, steps-1), "Unexpected spray duration")
        steps = remaining
        require(water == int(s["water"]) and water >= 3-budget, "Unexplained water change")
        ash.append(int(s["ash"]))
        total += int(s["smoke"])
    require(not steps and (budget == 3 or water == 3-budget), "Incomplete spray trial")
    require(total > 0 and f"MIST repeated budget={budget} massSteps={total} ash={ash[-1]} remaining={water}" in log,
            "Trace does not match observed totals")
    # The strip starts on the east side. Ambient fallout can affect both arms.
    result = dict(mask=mask, water=3-water, smoke=total, initial=ash[0], peak=max(ash), final=ash[-1],
                  blocked=sum(max(row) >= 2 for row in road), west=windows(road, 1), east=windows(road, -1))
    if circuit:
        signals = re.findall(r"^MIST circuit=(\d+) taint=(\d+) signal=(On|Off)$", log, re.M)
        require([int(i) for i, _, _ in signals] == list(range(count + 1)), "Incomplete circuit")
        require(all((taint, state) in (("5", "On"), ("0", "Off")) for _, taint, state in signals),
                "Wrong contamination signal")
        active = [int(i) for i, _, state in signals if state == "On"]
        require(any(0 < i < 12 for i in active) and any(12 < i < count for i in active)
                and not set(active).intersection((0, 12, count)), "Missing signal transition")
        result.update(active=active, staffed=[i for i, p in enumerate(present) if p], sprays=sprays)
    return result


def west_bank_job(entities):
    site = at(entities, "Dam.Folktails", 21, 28, 3)
    require("ConstructionSite" in site["Components"] and not stock(site), "Expected an unpaid dam")
    logs = stock(at(entities, "LargePile.Folktails", 29, 27, 3), "Stockpile").get("Log", 0)
    moving = logs_in_transit(entities, site)
    require(moving > 0 and moving + logs == 20, "Expected a log pickup for the west bank")
    return moving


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
    previous, charge, reserve = tower_state(source, through_road=mode == "builders" or mode in BUDGETS or mode in CIRCUITS)
    if mode == "builders":
        saved = trial/"haul.timber"
        require((previous, charge) == (3, 0) and tower_state(saved, through_road=True) == (3, 0, reserve),
                "Unexpected mist charge while preparing the crossing")
        _, entities = world(saved)
        return dict(water=previous, reserve=reserve, inTransit=west_bank_job(entities))
    if mode == "reload":
        require(charge and tower_state(trial/"after.timber") == (previous, 0, reserve), "Unexpected recharge")
        return dict(water=previous, reserve=reserve)
    require(mode in BUDGETS or mode in CIRCUITS, "Unknown mist trial")
    result = repeated(log, BUDGETS.get(mode, 3), len(player_steps(trial)), circuit=mode if mode in CIRCUITS else None)
    require((previous, charge) == (3, 0) and
            tower_state(trial/"final.timber", through_road=True) == (3-result["water"], 0, reserve),
            "Repeated spray changed reserve or overspent")
    _, opening = world(source)
    if any(e["Template"] == "Dam.Folktails" and e["Components"]["BlockObject"]["Coordinates"]
           == {"X": 21, "Y": 28, "Z": 3} for e in opening.values()):
        result["inTransit"] = west_bank_job(opening)
        _, final = world(trial/"final.timber")
        dam = at(final, "Dam.Folktails", 21, 28, 3)
        require(dam["Id"] == at(opening, "Dam.Folktails", 21, 28, 3)["Id"], "Dam replaced")
        result["delivered"] = stock(dam).get("Log", 0)
    if mode in CIRCUITS:
        require("inTransit" in result and (trial/"traffic").is_file(), "Expected builders and their traffic")
        sensor = at(final, "Wildfire.AirQualitySensor.Folktails", 26, 29, 3)
        data = sensor["Components"]["Wildfire.AirQualitySensor"]
        require((data["Metric"], data["Mode"], data["Threshold"]) == ("Contamination", "GreaterOrEqual", 1),
                "Wrong tower sensor settings")
        tower = at(final, "Wildfire.MistTower.Folktails", 25, 25, 3)
        wire = tower["Components"].get("Automatable", {}).get("Input")
        require(wire == (sensor["Id"] if mode == "automatic" else None), "Wrong tower wiring")
    return result


def warning_window(log):
    transitions = re.findall(r"^MIST ashWarning=(True|False) sample=(\d+)$", log, re.M)
    require([v for v, _ in transitions] == ["True", "False"] and
            "MIST panel warned=True visible=False" in log.splitlines(), "Expected one continuous ash warning")
    first, last = (int(i) for _, i in transitions)
    require(0 < first < last <= STEPS, "Invalid ash warning window")
    return first, last


def check_panel(trial):
    check_archive(trial)
    check_package(trial, "SeasonObserver")
    require((trial/"mist").read_text() == "open", "Expected an unrestricted tower")
    result = audit(trial, trial/"copy"/(trial.name+".timber"))
    require(result["final"] == 18 and result["water"] < 3, "Expected a full street and water left")
    return warning_window((trial/"game.log").read_text())


def passages(lines, ticks, count=STEPS):
    require(len(ticks) == count, "Missing mist ticks")
    # The tower surveys from east to west, while traffic is in world coordinates.
    road = tuple(f"{x},27,3" for x in range(23, 29))
    return street_passages(lines, ticks, road)


def hauling_legs(lines, ticks):
    # The entrance to the pile is one row south. A carrier can turn into
    # it between readings, so record arrivals separately from street spans.
    ends = {"22,27,3": "dam", "29,26,3": "pile"}
    interior = {f"{x},27,3" for x in range(23, 28)}
    route = interior | {"28,27,3", "28,26,3"}
    origins, crossing = {}, set()
    arrivals = dict(dam=0, pile=0)
    for line in lines:
        tick, actor, tile, _, _, _, behavior, _ = line.split("\t")
        if int(tick) not in ticks:
            continue
        if tile in ends:
            end = ends[tile]
            if actor in crossing and origins.get(actor, end) != end:
                arrivals[end] += 1
            origins[actor] = end
            crossing.discard(actor)
        elif tile not in route or behavior != "CarryRootBehavior":
            origins.pop(actor, None)
            crossing.discard(actor)
        elif tile in interior and actor in origins:
            crossing.add(actor)
    return arrivals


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
    require(len(results) == 2 and (results.keys() <= BUDGETS.keys() or results.keys() == CIRCUITS),
            "Expected two different water budgets or matched tower circuits")
    if "manual" in results:
        require(results["manual"]["sprays"], "Continuously staffed tower never sprayed")
    # The opening reading may be the restored field before the first dispatch.
    count = CIRCUIT_STEPS if results.keys() == CIRCUITS else STEPS
    ticks = match_plume_wind(left, right, minimum_ticks=count)[-count:]
    require(len({(r["mask"], r["initial"]) for r in results.values()}) == 1, "Different plume or initial ash")
    if (left/"traffic").exists():
        for trial in (left, right):
            result = results[(trial/"mist").read_text()]
            lines = audit_traffic(trial)
            result["observed"] = passages(lines, ticks, count)
            if "inTransit" in result:
                result["arrivals"] = hauling_legs(lines, ticks)
    return results


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        print(compare(*map(Path, sys.argv[2:])))
    elif sys.argv[1] == "panel":
        print("MIST ash warning shown and cleared", check_panel(Path(sys.argv[2])))
    else:
        print("MIST verified", audit(*map(Path, sys.argv[1:])))
