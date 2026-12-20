"""Check native payment and cloud lifetime independently from the live observer."""
import sys
import re
from pathlib import Path

from check import check_archive, check_package, digest, player_steps, require
from deck import at
from district_weather import match_plume_wind
from mill import stock
from rebuild import world
from traffic import audit as audit_traffic, require_paths, street_passages, windows


STEPS = 24
DOSES = {0: 3, 2: 3, 4: 3, 6: 2, 8: 2, 10: 2}
BUDGETS = {"reserved": 0, "limited": 1, "open": 3}


def tower_state(path, *, through_road=False):
    _, entities = world(path)
    if through_road:
        require_paths(entities.values(), ((x, 27, 3) for x in range(19, 29)))
    building, = (e for e in entities.values() if e["Template"] == "Wildfire.MistTower.Folktails")
    water = stock(building, "Wildfire.MistWater").get("Water", 0)
    tower = building["Components"]
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


def repeated(log, budget, completed):
    samples = [dict(item.split("=") for item in line.split()[1:])
               for line in log.splitlines() if line.startswith("MIST sample=")]
    require(len(samples) == STEPS + 1, "Expected an opening reading and 24 fire steps")
    require("MIST line=(28, 27, 3) along=(-1, 0, 0)" in log, "Wrong crossing")
    require("dose" in samples[0], "Older trials reset smoke density instead of adding equal doses")
    mask = int(samples[0]["dose"])
    require(0 < mask < 1 << 30, "Missing plume")
    road, ash = [], []
    water, steps = 3, 0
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
        # Only the first step of each three-step spray spends water.
        remaining = int(s["state"]) >> 12
        require(i > 0 or not remaining, "Unexpected opening spray")
        if remaining == 2 and not steps:
            water -= 1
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
    return dict(mask=mask, water=3-water, smoke=total, initial=ash[0], peak=max(ash), final=ash[-1],
                blocked=sum(max(row) >= 2 for row in road), west=windows(road, 1), east=windows(road, -1))


def west_bank_job(entities):
    site = at(entities, "Dam.Folktails", 21, 28, 3)
    require("ConstructionSite" in site["Components"] and not stock(site), "Expected an unpaid dam")
    logs = stock(at(entities, "LargePile.Folktails", 29, 27, 3), "Stockpile").get("Log", 0)
    moving = 0
    for e in entities.values():
        c = e["Components"]
        goods = c.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if goods.get("Good") != "Log":
            continue
        order = c.get("GoodReserver", {}).get("CapacityReservation", {})
        if order.get("Inventory") == site["Id"] + ":ConstructionSite" and order.get("GoodAmount") == goods:
            moving += goods["Amount"]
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
    previous, charge, reserve = tower_state(source, through_road=mode == "builders" or mode in BUDGETS)
    if mode == "builders":
        saved = trial/"haul.timber"
        require((previous, charge) == (3, 0) and tower_state(saved, through_road=True) == (3, 0, reserve),
                "Unexpected mist charge while preparing the crossing")
        _, entities = world(saved)
        return dict(water=previous, reserve=reserve, inTransit=west_bank_job(entities))
    if mode == "reload":
        require(charge and tower_state(trial/"after.timber") == (previous, 0, reserve), "Unexpected recharge")
        return dict(water=previous, reserve=reserve)
    require(mode in BUDGETS, "Unknown mist trial")
    result = repeated(log, BUDGETS[mode], len(player_steps(trial)))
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


def passages(lines, ticks):
    require(len(ticks) == STEPS, "Missing mist ticks")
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
    require(len(results) == 2 and results.keys() <= BUDGETS.keys(), "Expected two different water budgets")
    # The opening reading may be the restored field before the first dispatch.
    ticks = match_plume_wind(left, right, minimum_ticks=STEPS)[-STEPS:]
    require(len({(r["mask"], r["initial"]) for r in results.values()}) == 1, "Different plume or initial ash")
    if (left/"traffic").exists():
        for trial in (left, right):
            result = results[(trial/"mist").read_text()]
            lines = audit_traffic(trial)
            result["observed"] = passages(lines, ticks)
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
