"""Check native payment and cloud lifetime independently from the live observer."""
import json
import re
import sys
from pathlib import Path

from check import Reading, check_archive, check_package, digest, player_steps, require
from deck import at
from district_weather import match_plume_wind, read_wind
from mist_cleanup import check_challenge, check_cleanup, check_path, fallout
from mist_cloud import check_cloud, check_payment, check_expiry
from mist_refill import audit_refill, audit_return, read_checkpoint, tower_state
from mist_reload import quiet_street, shift_street
from rebuild import world
from saved_stock import stock
from traffic import audit as audit_traffic, logs_in_transit, street_exposure, street_passages, windows


STEPS = 24
CIRCUIT_STEPS = 32
DOSES = {0: 3, 2: 3, 4: 3, 6: 2, 8: 2, 10: 2}
BUDGETS = {"reserved": 0, "limited": 1, "open": 3}
CIRCUITS = {"manual", "automatic"}
SENSOR_TRIALS = CIRCUITS | {"recall"}
RECALL = dict.fromkeys((0, 2, 4, 20, 22, 24), 3)
TWO_PLUMES = dict.fromkeys((0, 2, 4, 12, 14, 16), 3)


def recall_trip(log, ticks, lines, result):
    """Follow the assigned operator through departure, entry and a later spray."""
    records = re.findall(r"^MIST operator=(\d+) tick=(\d+) actor=(-?\d+) job=(\S+) warning=(True|False)$", log, re.M)
    require([(int(i), int(t)) for i, t, *_ in records] == list(enumerate(ticks)), "Incomplete operator trace")
    require(result["staffed"] and result["sprays"], "No spray after recall")
    arrival = result["staffed"][0]
    require(0 < arrival <= 20 < result["sprays"][0], "Expected staffing between plumes")
    actor = records[arrival][2]
    require(actor != "-1" and all(row[2] == actor for row in records[arrival:]), "Operator changed after arrival")
    wait = [int(i) for i, _, a, job, warning in records[:arrival]
            if a == actor and job == "MistTower" and warning == "True"]
    require(wait and wait[0] in result["active"], "No route warning during the first plume")
    traffic = {int(t): (site, job, action) for t, a, _, site, _, _, job, action in
               (line.split("\t") for line in lines) if a == actor}
    walked = 0
    for i in range(wait[0], arrival):
        require(records[i][2] == actor and ticks[i] in traffic, "Lost the recalled operator")
        site, job, action = traffic[ticks[i]]
        require(site in ("Clear", "Absent"), "Operator entered danger on the way to the tower")
        if job == "WaitInsideIdlyWorkplaceBehavior" and action == "WalkInsideExecutor":
            require(site == "Clear" and i > wait[0], "Missing safe departure")
            walked += 1
    require(walked > 0 and all(r[4] == "False" for r in records[arrival:]), "Missing walk or stale route warning")
    return dict(warning=wait[0], walk_samples=walked, arrival=arrival)


def mist_samples(log):
    return [dict(item.split("=", 1) for item in line.split()[1:])
            for line in log.splitlines() if line.startswith("MIST sample=")]


def repeated(log, budget, completed, *, circuit=None):
    count = CIRCUIT_STEPS if circuit else STEPS
    samples = mist_samples(log)
    require(len(samples) == count + 1, f"Expected an opening reading and {count} fire steps")
    require("MIST line=(28, 27, 3) along=(-1, 0, 0)" in log, "Wrong crossing")
    require("dose" in samples[0], "Older trials reset smoke density instead of adding equal doses")
    mask = int(samples[0]["dose"])
    require(0 < mask < 1 << 30, "Missing plume")
    road, ash = [], []
    water, previous = 3, 0
    total = 0
    doses = RECALL if circuit == "recall" else TWO_PLUMES if circuit else DOSES
    present, sprays = [], []
    for i, s in enumerate(samples):
        require(int(s["sample"]) == i and int(s["revision"]) == int(samples[0]["revision"]) + i,
                "Skipped step")
        require(int(s["completed"]) == completed - count + i, f"Mist reading outside the final {count} fire steps")
        require(s["present"] in ("True", "False"), "Invalid staffing")
        present.append(s["present"] == "True")
        require(present[-1] or circuit in ("automatic", "recall"), "Operator left the tower")
        require(int(s.get("bands", -1)) == doses.get(i, 0), "Unequal smoke bands")
        require(int(s["dose"]) == (mask if i in doses else 0), "Unequal smoke dose")
        risks = list(map(int, s["road"].split(",")))
        require(len(risks) == 6 and all(0 <= risk <= 3 for risk in risks), "Unexpected road hazard")
        road.append(risks)
        cloud = int(s["state"])
        require(i > 0 or not cloud, "Unexpected opening spray")
        # A circuit can recall the operator between the spray and the reading.
        staffed = present[-1] or (i > 0 and present[-2])
        if check_cloud(previous, cloud, staffed):
            water -= 1
            sprays.append(i)
        previous = cloud
        require(water == int(s["water"]) and water >= 3-budget, "Unexplained water change")
        ash.append(int(s["ash"]))
        total += int(s["smoke"])
    require(not previous and (budget == 3 or water == 3-budget), "Incomplete spray trial")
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


def recovery(trial, source, log, paused):
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    files = source, trial / "swept.timber", trial / "final.timber"
    fields = [Reading(path) for path in files]
    first = fields[0].tick
    require([field.tick - first for field in fields] == [0, 60, 70], "Wrong challenge duration")
    require([tick - first for _, tick in player_steps(trial)] == list(range(1, 71)), "Skipped sweep step")
    # The control pauses the flags only after loading the common opening.
    start = fallout(fields[0], paused=False)
    mid, end = (fallout(field, paused=paused) for field in fields[1:])
    check_cleanup(start, mid, paused)
    rows = mist_samples(log)
    check_challenge(rows, mid, end, paused)
    sprays = [i for i, r in enumerate(rows) if int(r["state"]) >> 12 == 2]
    require(int(rows[0]["ash"]) == start.road, "Wrong opening street")
    if not paused:
        check_path(trial, log, (start, mid, end))
    for file, index in zip(files, (0, 60, 70)):
        require(tower_state(file, through_road=True) == (int(rows[index]["water"]), 0, 40),
                "Unexpected stored water, spray or reserve")
    return dict(sprays=sprays, road=mid.road, deposited=mid.stored - start.stored,
                smoke=int(rows[63]["smoke"]), fallout=end.total - mid.total)


def shift_response(rows, bands):
    """The save starts after the first debit. Only a fresh spray can spend water."""
    arrived = next((i for i, row in enumerate(rows) if row["present"] == "True"), -1)
    require(arrived >= 12 and len(rows) == arrived + 7, "Missing operator return or unexpected staffing")
    mask = int(rows[0]["dose"])
    require(0 < mask < 1 << 30, "Missing smoke footprint")
    previous = int(rows[0]["state"])
    require(previous >> 12 == 2, "Missing opening paid spray")
    spray = None
    for i, row in enumerate(rows):
        require(int(row["sample"]) == i == int(row["completed"]) == int(row["revision"]), "Skipped fire step")
        require(row["present"] == str(i >= arrived), "Unexpected staffing change")
        pulse = i in (0, 6, arrived)
        require((int(row["bands"]), int(row["dose"])) == ((bands, mask) if pulse else (0, 0)), "Unequal plume")
        if pulse:
            require(row["smoke"] == row["foot"] == "0", "Residual smoke before pulse")
        cloud = int(row["state"])
        if i and check_cloud(previous, cloud, row["present"] == "True"):
            require(spray is None and i > arrived, "Expected one new spray after the operator returned")
            spray = i
        previous = cloud
        require(int(row["water"]) == (3 if spray is None else 2), "Unexpected water debit")
    require(spray is not None and not previous, "Missing complete spray after the shift change")
    # Only the first off-duty pulse overlaps the paid droplets. At four
    # bands the street makes its own ash and blocks further settling.
    require(int(rows[1]["smoke"]) == int(rows[7]["smoke"]) == 6 * (bands - 1), "Unmatched street smoke")
    if bands == 3:
        require(int(rows[2]["ash"]) - int(rows[1]["ash"]) == 6 and
                int(rows[2]["smoke"]) == 0 < int(rows[8]["smoke"]), "Paid droplets failed to settle smoke")
    else:
        require(rows[1]["sources"] == rows[7]["sources"] == "6", "Missing natural fallout")
    smoke = [sum(int(row["smoke"]) for row in rows[i+1:i+6]) for i in (0, 6, arrived)]
    return dict(returned=arrived, spray=spray, smoke=smoke)


def audit_reload(trial, source, log, mode):
    rows = mist_samples(log)
    shift = mode != "reload"
    final = trial / ("final.timber" if shift else "after.timber")
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    opening_crew, (water, charge, reserve) = read_checkpoint(source, through_road=shift)
    closing_crew, tank = read_checkpoint(final, through_road=shift)
    require(opening_crew == closing_crew, "Changed tower or operator")
    require(water == 3 and tank == (2 if shift else 3, 0, reserve), "Unexpected stock, droplets or reserve")

    before, after = Reading(source), Reading(final)
    check_expiry(rows[:3], charge, before.air)
    require(after.tick == before.tick + len(rows) - 1, "Wrong number of fire steps")
    # The two .125 reloads predate both the road and dispatch observations.
    legacy = not shift and json.loads((trial / "steam-build.json").read_text())["mod"] == "0.1.0.125"
    if not legacy:
        ticks = [tick for _, tick in player_steps(trial)]
        require(ticks == list(range(before.tick + 1, after.tick + 1)), "Missing field updates")

    if not shift:
        require(len(rows) == 3, "Expected exactly two steps until expiry")
        quiet_street(rows, before, after, legacy=legacy)
        return dict(water=water, reserve=reserve)

    hours = re.findall(r"^MIST shift=(\d+) working=(True|False)$", log, re.M)
    require(hours == [(str(i), str(i >= 12)) for i in range(len(rows))], "Unexpected working hours")
    require(reserve == 40, "Wrong shift reserve")
    shift_street(rows, before, after)
    return shift_response(rows, 3 if mode == "shift-light" else 4)


def audit(trial, source):
    mode = (trial / "mist").read_text()
    log = (trial/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    if mode in ("return-clear", "return-smoke"):
        return audit_return(trial, source, mode, log)
    if mode in ("hold", "refill", "carry"):
        return audit_refill(trial, source, mode, log)
    if mode == "raised":
        require("MIST raised staffed=True warning=True reserved=0" in log.splitlines(), "Missing tower warning")
        require(tower_state(trial / "raised.timber") == (0, 0, 0), "Raised tower drew water")
        require("MIST restored warning=False water=4" in log.splitlines(), "No recovery after restoring one tile")
        require(tower_state(trial / "restored.timber") == (4, 0, 0), "Expected a full tank after repair")
        return dict(raised=True, water=0, restored=4)
    expected = ",".join(f"({x}, 27, 3)" for x in range(28, 22, -1))
    require(f"MIST coverage {expected}" in log.splitlines(), "Expected six visible street tiles")
    if mode in ("reload", "shift", "shift-light"):
        return audit_reload(trial, source, log, mode)
    if mode in ("sweep", "clogged"):
        return recovery(trial, source, log, mode == "clogged")
    if mode in ("street", "reserve"):
        paid = trial / "paid.timber"
        water, droplets, reserve = tower_state(paid)
        require(reserve == (40 if mode == "reserve" else 0) and water == 3, "Wrong stock or reserve after spray")
        check_payment(mist_samples(log), droplets, Reading(paid).air)
        return dict(water=water, droplets=droplets, reserve=reserve)
    previous, charge, reserve = tower_state(source, through_road=mode == "builders" or mode in BUDGETS or mode in SENSOR_TRIALS)
    if mode == "builders":
        saved = trial/"haul.timber"
        require((previous, charge) == (3, 0) and tower_state(saved, through_road=True) == (3, 0, reserve),
                "Unexpected mist charge while preparing the crossing")
        _, entities = world(saved)
        return dict(water=previous, reserve=reserve, inTransit=west_bank_job(entities))
    require(mode in BUDGETS or mode in SENSOR_TRIALS, "Unknown mist trial")
    result = repeated(log, BUDGETS.get(mode, 3), len(player_steps(trial)), circuit=mode if mode in SENSOR_TRIALS else None)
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
    if mode in SENSOR_TRIALS:
        require("inTransit" in result and (trial/"traffic").is_file(), "Expected builders and their traffic")
        sensor = at(final, "Wildfire.AirQualitySensor.Folktails", 26, 29, 3)
        data = sensor["Components"]["Wildfire.AirQualitySensor"]
        require((data["Metric"], data["Mode"], data["Threshold"]) == ("Contamination", "GreaterOrEqual", 1),
                "Wrong tower sensor settings")
        tower = at(final, "Wildfire.MistTower.Folktails", 25, 25, 3)
        wire = tower["Components"].get("Automatable", {}).get("Input")
        require(wire == (sensor["Id"] if mode == "automatic" else None), "Wrong tower wiring")
        if mode == "recall":
            ticks = [tick for _, tick in player_steps(trial)][-CIRCUIT_STEPS-1:]
            result["recall"] = recall_trip(log, ticks, (trial / "traffic.tsv").read_text().splitlines(), result)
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


MIST_ROAD = tuple(f"{x},27,3" for x in range(23, 29))


def passages(lines, ticks, count=STEPS):
    require(len(ticks) == count, "Missing mist ticks")
    return street_passages(lines, ticks, MIST_ROAD)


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
    if results.keys() == {"return-clear", "return-smoke"}:
        require(("taintedPeak" in results["return-clear"]) == ("taintedPeak" in results["return-smoke"]),
                "Mixed crossing recordings")
        match_plume_wind(left, right, minimum_ticks=40)
        return results
    if results.keys() == {"refill", "hold"}:
        # The refill trial runs longer to follow the actual operator.
        def weather(folder):
            ticks = [tick for _, tick in player_steps(folder)]
            readings = read_wind((folder / "wind.tsv").read_text(), ticks, held=False)
            return list(readings.items())[:18]
        require(weather(left) == weather(right), "Different wind during heat comparison")
        return results
    if results.keys() == {"sweep", "clogged"}:
        match_plume_wind(left, right, minimum_ticks=70)
        require(results["sweep"]["smoke"] < results["clogged"]["smoke"] and
                results["sweep"]["fallout"] > results["clogged"]["fallout"] == 0,
                "Expected less smoke and fresh fallout where the paths were cleared")
        return results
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
            # The east-to-west survey before dosing supplies the prior
            # field for the first move, even if no traffic was recorded yet.
            samples = mist_samples((trial/"game.log").read_text())
            opening, *risks = [list(map(int, s["road"].split(","))) for s in samples]
            result["entries"], result["exposure"] = street_exposure(
                lines, ticks, MIST_ROAD[::-1], risks, opening=opening)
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
