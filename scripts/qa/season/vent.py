"""Check a powered street on the Warden's round trip."""
from pathlib import Path
import re
import sys

from check import check_archive, check_package, digest, require, Reading, player_steps
from incident import write_advanced, verify_advanced
from district import world
from district_weather import match_plume_wind
from waterfalls import supply


def calm(data):
    old = b'"WindService":{"WindStrength":0.8280157,'
    require(data.count(old) == 1, "Expected the archived crosswind")
    return data.replace(old, b'"WindService":{"WindStrength":0.08,')


OAK = 65 + 128 * (56 + 128 * 16)


def workers(save):
    entities = world(save)["Entities"]
    post, = [e for e in entities if e['Template'] == "Wildfire.WardenStation.IronTeeth"]
    wheel, = [e for e in entities if e['Template'] == "LargePowerWheel.IronTeeth"]

    def employees(building):
        return {e["Id"] for e in entities if e["Components"].get("Worker", {}).get("Workplace") == building["Id"]}

    warden, = employees(post)
    return warden, employees(wheel), supply(post)


def readings(log, prefix="VENT tick="):
    return [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
            if line.startswith(prefix)]


def count_smoke(samples, across):
    total = [0] * 7
    verge = 0
    for i, sample in enumerate(samples):
        levels, grades, risks = (list(map(int, sample[k].split(","))) for k in ("smoke", "grades", "risks"))
        require(len(levels) == len(grades) == len(risks) == 7, "Missing approach tile")
        if i in (0, 4, 8, 12):
            require(0 <= levels[2] <= 3 and grades[2] == (5 if levels[2] else 0), "Unmatched dose")
        if i in (1, 5, 9, 13):
            require(grades[2] == 5, "Missing pulse")
        for j, (level, grade, risk) in enumerate(zip(levels, grades, risks)):
            if grade:
                require(level > 0 and grade == 5 and risk >= 3, "Unexpected contamination on the path")
                total[j] += 1
        if across:
            level, grade = map(int, sample["verge"].split(","))
            if grade:
                require(level > 0 and grade == 5, "Unexpected outlet contamination")
                verge += 1
    return total, verge


def response(samples):
    require(samples[0]["fire"] == "0" and int(samples[1]["fire"]) > 0, "Expected the oak to ignite")
    require((samples[0]["water"], samples[0]["loaded"]) == ("5", "False"), "Unprepared station")
    loaded = [i for i, s in enumerate(samples) if s["loaded"] == "True"]
    require(loaded and loaded == list(range(loaded[0], loaded[-1] + 1)), "Expected one tank load")
    hit = loaded[-1] + 1
    require(hit < len(samples) and samples[hit]["reason"] == "Applied" and samples[hit]["loaded"] == "False",
            "Expected one paid spray")
    require(all(s["water"] == ("5" if i < loaded[0] else "4") for i, s in enumerate(samples[:hit + 1])),
            "Did not debit station at pickup")
    require(samples[hit]["fire"] == "0" and int(samples[hit - 1]["fire"]) > 0, "Missed oak")
    require(samples[hit]["phase"] == "Returning", "Missing return")
    idle = next((i for i, s in enumerate(samples) if i > hit and s["phase"] == "Idle"), None)
    require(idle is not None, "Return unfinished")
    require(all(int(s["risk"]) >= 0 for s in samples[:idle]), "Invalid Warden location")
    return dict(spray=hit, idle=idle, blocked=sum(s["reason"] == "UnsafeRoute" for s in samples[:hit]),
                exposed=sum(int(s["risk"]) > 1 for s in samples[:idle]))


def outlet_contact(samples, route):
    """Check the occupied tile on either side of a smoke update using native ticks."""
    contacts = [s for s in samples if s["phase"] == "Returning" and int(s["risk"]) >= 2]
    require(len(contacts) == 1, "Expected one hazardous return reading")
    contact = contacts[0]
    tick = int(contact["tick"])

    def position(row):
        return tuple(float(row[k]) for k in "xyz")

    require(tuple(map(int, position(contact))) == (63, 58, 16) and contact["verge"] == "1,5",
            "Missing contaminated smoke at the outlet")
    for before, after in zip(route, route[1:]):
        if int(before["step"]) != tick - 1 or int(after["step"]) != tick:
            continue
        require(int(after["elapsed"]) == int(before["elapsed"]) + 1, "Skipped movement tick")
        require(position(before) == position(contact) and before["risk"] == "0", "Outlet was not clear on arrival")
        require(position(after) != position(contact) and after["risk"] == "0", "Warden did not leave the hazard")
        return tick
    raise ValueError("Missing route at smoke update")


def audit(trial, source):
    check_archive(trial)
    check_package(trial, "SeasonObserver")
    mode = (trial / "fan").read_text()
    setup = mode in ("vent-build", "vent-across")
    across = mode.startswith("vent-across")
    log = (trial / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    before = Reading(source, 128)
    end = Reading(trial / ("ready.timber" if setup else "after.timber"), 128)
    ticks = [tick for _, tick in player_steps(trial)]
    require(ticks == list(range(before.tick + 1, end.tick + 1)), "Missing step")
    warden, crew, water = workers(end.path)
    if setup:
        require(f"VENT powered={len(ticks)} reach={2 if across else 7}" in log and water == 5 and crew,
                "Expected staffed wheel and stocked station")
        require(end.cells[OAK] == 0x110f, "Oak changed during setup")
        return end.tick
    samples = readings(log)
    require(len(samples) == 48 and [int(s["tick"]) for s in samples] == ticks, "Missing street reading")
    require(workers(source) == (warden, crew, 5), "Crew changed")
    result = response(samples)
    expected = 0 if mode.endswith("-stop") else 1000
    duration = max(16, result["idle"] + 1)
    require(all(int(s["power"]) == expected for s in samples[:duration]), "Wrong power during plume or response")
    require(water == int(samples[-1]["water"]), "Missing station water")
    shots = re.findall(r'^wildfire_warden beaver=(\S+) phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    require(shots == [(warden, str(OAK))], "Wrong Warden or spray")
    return dict(result, smoke=count_smoke(samples, across))


def compare(left, right):
    results = {}
    identities = []
    for trial, command in ((left, "stop"), (right, "run")):
        layout, flag = (trial / "fan").read_text().rsplit("-", 1)
        require(layout in ("vent", "vent-across") and flag == command, "Expected stopped then running trials")
        source = trial / "copy" / (trial.name + ".timber")
        results[command] = audit(trial, source)
        identities.append((layout, digest(source), digest(trial / "steam-build.json"), check_package(trial, "SeasonObserver")))
    require(identities[0] == identities[1], "Unmatched control")
    match_plume_wind(left, right, 48)
    return results


if __name__ == "__main__":
    if sys.argv[1] == "calm":
        source, dest = map(Path, sys.argv[2:])
        require(digest(source) == "1d9211f9965d4a53dab27f2be6a8e4d052324e11f701c02ecc60d1c8c1d1ecaa", "Wrong colony")
        write_advanced(source, dest, calm)
        verify_advanced(source, dest, calm)
    elif sys.argv[1] == "contact":
        trial = Path(sys.argv[2])
        require((trial / "fan").read_text() == "vent-across-run", "Expected the powered crossing")
        audit(trial, trial / "copy" / (trial.name + ".timber"))
        log = (trial / "game.log").read_text()
        print(outlet_contact(readings(log), readings(log, "WARDEN_ROUTE elapsed=")))
    elif sys.argv[1] == "compare":
        print(compare(*map(Path, sys.argv[2:])))
    else:
        print(audit(*map(Path, sys.argv[1:])))
