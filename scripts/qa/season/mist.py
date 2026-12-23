"""Check native payment and cloud lifetime independently from the live observer."""
import sys
import re
from pathlib import Path
from typing import NamedTuple

from check import Reading, check_archive, check_package, digest, player_steps, require
from deck import at
from district_weather import match_plume_wind, read_wind
from mill import stock
from mist_cloud import check_payment, check_expiry
from rebuild import world
from traffic import audit as audit_traffic, logs_in_transit, require_paths, street_exposure, street_passages, windows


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


def tower_state(path, *, through_road=False):
    _, entities = world(path)
    if through_road:
        require_paths(entities.values(), ((x, 27, 3) for x in range(19, 29)))
    building, = (e for e in entities.values() if e["Template"] == "Wildfire.MistTower.Folktails")
    water = stock(building, "Wildfire.MistWater").get("Water", 0)
    tower = building["Components"]
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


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
    water, steps = 3, 0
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


class Fallout(NamedTuple):
    road: int
    loose: int
    stored: int
    carried: int
    district: int = 0

    @property
    def total(self):
        # The six paths are part of the loose ash on the whole map.
        return self.loose + self.stored + self.carried + self.district


def fallout(path):
    field = Reading(path)
    _, entities = world(path)
    flags = [e for e in entities.values() if e["Template"] == "GathererFlag.Folktails"]
    require(len(flags) == 3, "Expected the same three Gatherer Flags")
    stored = sum(stock(e, "Wildfire.FertileAshOutput").get("ContaminatedAsh", 0) for e in flags)
    # A gatherer whose flag closes mid-trip returns the good to the district.
    center, = (e for e in entities.values() if e["Template"] == "DistrictCenter.Folktails")
    district = stock(center, "SimpleOutputInventory").get("ContaminatedAsh", 0)
    hands = [e["Components"].get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
             for e in entities.values()]
    carried = sum(item["Amount"] for item in hands if item.get("Good") == "ContaminatedAsh")
    loose = sum((v >> 9) & 7 for v in field.air if (v >> 12) & 7 == 5)
    west = 23 + 50 * (27 + 50 * 3)
    road = sum((v >> 9) & 7 for v in field.air[west:west+6] if (v >> 12) & 7 == 5)
    return Fallout(road, loose, stored, carried, district)


def check_cleanup(start, mid, paused):
    require(start == Fallout(18, 34, 6, 1), "Expected a full road and one returning gatherer")
    require(start.total == mid.total, "Lost or duplicated ash while the street cleared")
    if paused:
        require(mid == Fallout(18, 34, 6, 0, 1), "Expected the interrupted delivery at the district")
    else:
        require(mid.road < start.road and mid.stored > start.stored, "No road cleanup or deposit")


def recovery(trial, source, log, paused):
    swept = trial/"swept.timber"
    final = trial/"final.timber"
    start = fallout(source)
    mid = fallout(swept)
    end = fallout(final)
    print(start, mid, end)
    check_cleanup(start, mid, paused)
    rows = mist_samples(log)
    require(len(rows) == 71 and all(int(r["sample"]) == i and int(r["revision"]) == int(rows[0]["revision"]) + i
                                    for i, r in enumerate(rows)), "Missing sweep reading")
    require([int(rows[i]["ash"]) for i in (0, 60, 70)] == [start.road, mid.road, end.road], "Saved road differs")
    # Natural fallout marks each path as a source for one step. The tower
    # can first use those columns when the source clears on the next step.
    require([(r["smoke"], r["sources"]) for r in rows[60:63]] ==
            [("0", "0"), ("18", "6"), ("12", "0")], "Unequal smoke challenge")
    require(all(r["present"] == "True" for r in rows[60:63]), "Operator left before the challenge")
    sprays = [i for i, r in enumerate(rows) if int(r["state"]) >> 12 == 2]
    require(sprays == ([] if paused else [63]), "Unexpected spray after gathering")
    require(int(rows[62]["water"]) - int(rows[63]["water"]) == len(sprays), "Wrong water debit")
    require(Reading(swept).tick - Reading(source).tick == 60 and
            Reading(final).tick - Reading(swept).tick == 10, "Wrong challenge duration")
    for file, index in ((source, 0), (swept, 60), (final, 70)):
        require(tower_state(file, through_road=True) == (int(rows[index]["water"]), 0, 40),
                "Unexpected stored water, spray or reserve")
    return dict(sprays=sprays, road=mid.road, deposited=mid.stored - start.stored,
                smoke=int(rows[63]["smoke"]), fallout=end.total - mid.total)


def heat_window(rows, protected):
    # One opening observation, followed by 18 consecutive fire updates.
    require(len(rows) == 19, "Incomplete heat exposure window")
    starts = [] if protected else [2, 8, 14]
    for i, row in enumerate(rows):
        expected_water = 3 - sum(start <= i for start in starts)
        duration = sum(max(0, 2 - (i - start)) for start in starts if start <= i)
        require(int(row["water"]) == expected_water and int(row["state"]) >> 12 == duration,
                "Unexpected spray timing or water debit")
        require(int(row["reserve"]) == (200 if protected else 40), "Wrong reserve during heat pulses")
        if i <= 14:
            require(row["staffed"] == "True", "Unstaffed during the three pulses")
    peaks = [int(row["peak"]) for row in rows[1:]]
    require(all(peaks[i] >= 4 for i in (0, 6, 12)), "Missed a pulse at the tower threshold")
    return dict(spent=len(starts), heat=sum(int(r["heat"]) for r in rows[1:]),
                peak=max(peaks), hot=sum(v >= 4 for v in peaks), wet=sum(int(r["wet"]) for r in rows[1:]))


def confirm_delivery(rows, resumed):
    # While raising the reserve, the existing trip may finish but the
    # operator cannot spend the load until the player releases it.
    filled = next((i for i, r in enumerate(rows) if r["water"] == "4"), None)
    require(filled is not None and 0 < filled <= len(rows) - 8, "Missing loaded return or reserve interval")
    for row in rows[:filled]:
        require((row["cargo"], row["reserved"], row["water"]) == ("4", "4", "0"), "Water lost in transit")
    for row in rows[filled:]:
        require(row["cargo"] == row["reserved"] == "0", "Duplicate delivery")
    require(all(r["water"] == "4" and r["state"] == "0" for r in rows[filled:-1]), "Premature spray")
    # The observer records before moving the slider. The carrying save
    # includes the new reserve, while the departure sample still shows 40.
    for i, row in enumerate(rows):
        raised = (resumed or i > 0) and i <= filled + 5
        require(row["reserve"] == ("200" if raised else "40"), "Missing reserve transition")
    require(int(rows[filled + 1]["peak"]) >= 4 and int(rows[-2]["peak"]) >= 4, "Missing heat challenge")
    require(rows[-1]["water"] == "3" and int(rows[-1]["state"]) >> 12 == 2, "Wrong first spray")
    return filled


def refill_worker(path, loaded):
    _, entities = world(path)
    tower, = (e for e in entities.values() if e["Template"] == "Wildfire.MistTower.Folktails")
    worker, = (e for e in entities.values() if e["Components"].get("Worker", {}).get("Workplace") == tower["Id"])
    c = worker["Components"]
    target = tower["Id"] + ":Wildfire.MistWater"
    reservations = [e["Id"] for e in entities.values() if
                    e["Components"].get("GoodReserver", {}).get("CapacityReservation", {}).get("Inventory") == target]
    require(reservations == ([worker["Id"]] if loaded else []), "Unexpected tower capacity reservations")
    if loaded:
        goods = c["GoodCarrier"]["CarriedGood"]["GoodAmount"]
        require(goods == {"Good": "Water", "Amount": 4} == c["GoodReserver"]["CapacityReservation"]["GoodAmount"],
                "Wrong cargo or destination amount")
    else:
        require("GoodCarrier" not in c, "Operator still carrying after delivery")
    return tower["Id"], worker["Id"]


def return_trip(rows, smoke):
    require([int(r["return"]) for r in rows] == list(range(41)), "Missing return samples")
    require([int(r["tick"]) for r in rows] == list(range(41)), "Skipped field during return")
    filled = next((i for i, r in enumerate(rows) if r["water"] == "4"), None)
    require(filled is not None and filled > 0 and rows[-1]["staffed"] == "True", "Operator did not finish the trip")
    for i, r in enumerate(rows):
        require(r["safe"] in ("True", "False"), "Missing operator safety reading")
        state = int(r["cargo"]), int(r["held"]), int(r["water"])
        require(state == ((4, 4, 0) if i < filled else (0, 0, 4)), "Return cargo or reservation mismatch")
    plume = [int(r["smoke"]) for r in rows]
    if smoke:
        require(plume[0] == 0 and any(plume[1:filled]), "Missing plume before delivery")
    else:
        require(not any(plume), "Unexpected smoke in control")
    return dict(delivered=filled, unsafe=sum(r["safe"] == "False" for r in rows[:filled]), peak=max(plume))


def audit_return(trial, source, mode, log):
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    end = trial / "final.timber"
    require(tower_state(source) == (0, 0, 200) and tower_state(end) == (4, 0, 200), "Tower stock or reserve changed")
    require(refill_worker(source, True) == refill_worker(end, False), "Different operator or tower")
    start = Reading(source).tick
    require(Reading(end).tick == start + 40, "Wrong final fire step")
    require([tick for _, tick in player_steps(trial)] == list(range(start + 1, start + 41)), "Missing fire step")
    rows = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
            if line.startswith("MIST return=")]
    return return_trip(rows, mode == "return-smoke")


def audit_refill(trial, source, mode, log):
    rows = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
            if line.startswith("MIST refill=")]
    require(rows and [int(row["refill"]) for row in rows] == list(range(1, len(rows) + 1)), "Missing refill samples")
    ticks = [tick for _, tick in player_steps(trial)]
    opening = Reading(source).tick
    require(ticks == list(range(opening + 1, opening + len(rows))), "Missing or repeated fire step")
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    if mode == "carry":
        require(tower_state(source) == (0, 0, 200), "Unexpected carrying save")
        worker = refill_worker(source, True)
        result = {}
        loaded = trial / "restored.timber"
    else:
        require(tower_state(source) == (3, 0, 40), "Wrong opening reserve")
        worker = refill_worker(source, False)
        result = heat_window(rows[:19], mode == "hold")
        if mode == "hold":
            require(len(rows) == 19 and tower_state(trial / "held.timber") == (3, 0, 200), "Spent protected water")
            return result
        loaded = trial / "carrying.timber"
    require(tower_state(loaded) == (0, 0, 200) and refill_worker(loaded, True) == worker, "Wrong refill trip")
    start = Reading(loaded).tick - opening
    require(0 <= start < len(rows) and (start == 0) == (mode == "carry"), "Wrong carrying checkpoint tick")
    filled = confirm_delivery(rows[start:], mode == "carry")
    result["returnSteps"] = Reading(trial / "full.timber").tick - Reading(loaded).tick
    require(result["returnSteps"] == filled, "Delivery time differs from save")
    for key, amount, reserve, duration in (("full", 4, 200, 0), ("spray", 3, 40, 2)):
        path = trial / (key + ".timber")
        water, state, setting = tower_state(path)
        require((water, setting, state >> 12) == (amount, reserve, duration), "Wrong tank after delivery")
        require(refill_worker(path, False) == worker, "Tower or operator changed during refill")
    return result


def shift_response(rows, bands):
    """The save starts after the first debit. Only a fresh spray can spend water."""
    arrived = next((i for i, row in enumerate(rows) if row["present"] == "True"), -1)
    require(arrived >= 12 and len(rows) == arrived + 7, "Missing operator return or unexpected staffing")
    mask = int(rows[0]["dose"])
    require(0 < mask < 1 << 30, "Missing smoke footprint")
    sprays = [i for i, row in enumerate(rows) if i and int(row["state"]) >> 12 == 2]
    require(len(sprays) == 1 and sprays[0] > arrived, "Expected one new spray after the operator returned")
    spray, = sprays
    require(spray + 2 < len(rows), "Missing end of spray")
    for i, row in enumerate(rows):
        require(int(row["sample"]) == i == int(row["completed"]) == int(row["revision"]), "Skipped fire step")
        require(row["present"] == str(i >= arrived), "Unexpected staffing change")
        pulse = i in (0, 6, arrived)
        require((int(row["bands"]), int(row["dose"])) == ((bands, mask) if pulse else (0, 0)), "Unequal plume")
        if pulse:
            require(row["smoke"] == row["foot"] == "0", "Residual smoke before pulse")
        age = i if i < spray else i - spray
        require(int(row["state"]) >> 12 == max(0, 2 - age), "Paid spray did not expire on time")
        require(int(row["water"]) == (3 if i < spray else 2), "Unexpected water debit")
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


def audit_shift(trial, source, log, bands):
    rows = mist_samples(log)
    hours = re.findall(r"^MIST shift=(\d+) working=(True|False)$", log, re.M)
    require(hours == [(str(i), str(i >= 12)) for i in range(len(rows))], "Unexpected working hours")
    final = trial / "final.timber"
    require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
    require(refill_worker(source, False) == refill_worker(final, False), "Changed tower or operator")
    before, after = Reading(source), Reading(final)
    ticks = [tick for _, tick in player_steps(trial)]
    require(ticks == list(range(before.tick + 1, after.tick + 1)) and len(rows) == len(ticks) + 1, "Missing field updates")
    water, charge, reserve = tower_state(source, through_road=True)
    require((water, reserve) == (3, 40), "Wrong shift opening stock or reserve")
    check_expiry(rows[:3], charge, before.air)
    require(tower_state(final, through_road=True) == (2, 0, reserve), "Unmatched closing water or reserve")
    return shift_response(rows, bands)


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
    if mode in ("shift", "shift-light"):
        return audit_shift(trial, source, log, 3 if mode == "shift-light" else 4)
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
    if mode == "reload":
        require(digest(source) == digest(trial / "copy" / (trial.name + ".timber")), "Changed starting save")
        before = Reading(source)
        after = trial / "after.timber"
        check_expiry(mist_samples(log), charge, before.air)
        require(Reading(after).tick == before.tick + 2, "Wrong expiry tick")
        require(previous == 3 and tower_state(after) == (previous, 0, reserve), "Unexpected recharge")
        return dict(water=previous, reserve=reserve)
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
