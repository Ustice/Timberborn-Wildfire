"""Follow the actual alarm, tower water and bucket receipts on the same hillside."""
import re
import sys
from pathlib import Path

from bell_backup import tanks
from bell_water import audit_water, check_buckets
from check import Reading, check_archive, check_package, digest, player_steps, require
from district import duties, water_trips, world
from district_weather import match_plume_wind
from incident import PINE, verify_advanced, write_advanced
from mill import stock
from mist import tower_state


def pollute(data):
    """Simulate the loss of clean banks without changing depth or inventing a new route."""
    pattern = rb'"WaterColumns":\{"Array":"([^"]+)"'
    columns, = re.findall(pattern, data)
    fields = []
    for entry in columns.split(b" "):
        if entry == b"0":
            fields.append(entry)
            continue
        depth, contamination, overflow, floor, previous = entry.split(b":")
        if float(depth) > 0 and float(contamination) == 0:
            contamination = b"0.2"
        fields.append(b":".join((depth, contamination, overflow, floor, previous)))
    updated = b" ".join(fields)
    require(data.count(columns) == 1 and updated != columns, "Expected a unique clean water map")
    return data.replace(columns, updated)


def check_bell(trial, source, end, log, tanks_only):
    before, after = (world(save)["Entities"] for save in (source, end))
    for entities in (before, after):
        bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
        require(bell["Components"]["Wildfire.FireBell"]["AllowTankWater"], "Lost tank backup")
    flow = audit_water((trial / "bell-water.txt").read_text().splitlines(), tanks(before), tanks(after), allow_tank=True)
    rows = duties(log)
    pours = water_trips(rows, after)
    check_buckets(flow, rows, pours)
    shore = sum(origin == "-" for _, origin in flow.pickups)
    if tanks_only:
        require(shore == 0 and flow.tank_throws, "Expected only emergency tank water after the banks closed")
    else:
        require(pours and flow.deposits and shore == len(flow.pickups), "Expected shore suppression and returns")
    return dict(shore=shore, tank=len(flow.pickups) - shore,
                thrown=len(pours), returned=sum(flow.deposits.values()), carrying=len(flow.carried))


def verify_sprays(log, samples):
    # The operator can arrive and spray between two readings. Reconstruct
    # that pair from native stock events instead of treating 0 -> 3 as a
    # partial delivery or assuming a free spray.
    events = [int(n) for n in re.findall(r"^HILL transfer=\w+ water=(\d+)$", log, re.M)]
    expected = []
    water, remaining = 4, 0
    charges = refills = 0
    for sample in samples:
        stock, cloud = int(sample["water"]), int(sample["cloud"])
        steps = cloud >> 12
        require(0 <= stock <= 4 and (steps or not cloud), "Invalid tower state")
        if steps == 2:
            require(not remaining and sample["present"] == "True", "Unstaffed or overlapping spray")
            charges += 1
        else:
            require(steps == max(remaining - 1, 0), "Changed spray lifetime")
        added = stock + (steps == 2) - water
        if added:
            require(water == 0 and 0 < added <= 4, "Unexpected transfer")
            refills += added
            expected.append(added)
        if steps == 2:
            expected.append(stock)
        water, remaining = stock, steps
    require(expected == events, "Tower payments disagree with inventory events")
    return charges, refills


def carried(entities):
    loaded = set()
    for entity in entities:
        cargo = stock(entity, "Wildfire.WardenEquipment")
        if not cargo:
            continue
        require(cargo == {"Water": 1} and
                entity["Components"]["Wildfire.BorrowedReturn"]["Assigned"], "Unbound bucket")
        loaded.add(entity["Id"].replace("-", ""))
    return loaded


def tank_returns(lines):
    # The same tank can lose and gain unrelated water while the crew
    # walks back. Count only a direct bucket debit and one-unit credit.
    amounts = {}
    debit = False
    count = 0
    for line in lines:
        kind, owner, change, stock_after, _, _ = line.split()
        if kind == "tank":
            if debit and change == "None" and int(stock_after) == amounts[owner] + 1:
                count += 1
            amounts[owner] = int(stock_after)
        debit = kind == "bucket" and change == "None" and stock_after == "0"
    return count


def recall(trial, source, end, log):
    before, after = (world(save)["Entities"] for save in (source, end))
    opening = carried(before)
    require(opening and list(tanks(before).values()) == [30] * 4, "Expected unused water and full tanks")
    require(not any(e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers") for e in after),
            "Expected withdrawal of workplace permission")
    lines = (trial / "bell-water.txt").read_text().splitlines()
    flow = audit_water(lines, tanks(before), tanks(after), allow_tank=False, saved_shore=opening)
    rows = duties(log)
    check_buckets(flow, rows, [])
    require(not flow.pickups and flow.opening == opening and not flow.throws, "New duty after recall")
    require(flow.carried.keys() == carried(after), "Saved water missing or duplicated")
    require(set(flow.deposits) == opening and not flow.carried, "Unused water still in transit")

    def bell_stock(entities):
        bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
        return stock(bell, "Wildfire.BucketReturns").get("Water", 0)

    levels = [bell_stock(before)] + [int(n) for n in re.findall(r"^HILL bell=(\d+)$", log, re.M)]
    require(levels[-1] == bell_stock(after), "Bell inventory disagrees with save")
    received = sum(max(0, b - a) for a, b in zip(levels, levels[1:]))
    credits = tank_returns(lines)
    require(received and credits + received == len(opening), "Missing bell fallback or storage credit")
    return dict(recovered=len(opening), bell=received, tanks=credits)


def audit(trial, source):
    check_archive(trial)
    check_package(trial, "SeasonObserver")
    log = (trial / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    mode = (trial / "mist").read_text()
    setup = mode == "hill-setup"
    end = trial / ("ready.timber" if setup else "end.timber")
    start, finish = Reading(source), Reading(end)
    ticks = [tick for _, tick in player_steps(trial)]
    require(ticks == list(range(start.tick + 1, finish.tick + 1)), "Missing fire step")
    if setup:
        require("DISTRICT site=(34, 22, 4) orientation=Cw90 access=(36, 22, 4)" in log, "Wrong hillside frontage")
        require(tower_state(end) == (4, 0, 0) and finish.cells[PINE.cell] >> 13, "Expected full tank and burning pine")
        return finish.tick
    if mode == "hill-recall":
        require(len(ticks) == 80, "Incomplete return window")
        return recall(trial, source, end, log)
    require(mode in ("hill-hold", "hill-spray", "hill-tank") and tower_state(source) == (4, 0, 0), "Wrong starting tower")
    samples = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
               if line.startswith("HILL tick=")]
    require(len(samples) == 80 and [int(s["tick"]) for s in samples] == ticks, "Missing street sample")
    charges, refills = verify_sprays(log, samples)
    hold = mode == "hill-hold"
    require((charges == 0) == hold, "Unexpected reserve behavior")
    final = int(samples[-1]["water"]), int(samples[-1]["cloud"]), 200 if hold else 0
    require(tower_state(end) == final, "Tower save mismatch")
    buckets = check_bell(trial, source, end, log, mode == "hill-tank")
    return dict(buckets=buckets, sprays=charges, refill=refills,
                heat=sum(int(s["heat"]) for s in samples), smoke=sum(int(s["smoke"]) for s in samples),
                ash=max(int(s["ash"]) for s in samples), pine_steps=sum(int(s["flame"]) > 0 for s in samples))


def compare(left, right):
    results = {}
    identities = []
    for trial in (left, right):
        source = trial / "copy" / (trial.name + ".timber")
        results[(trial / "mist").read_text()] = audit(trial, source)
        identities.append((digest(source), digest(trial / "steam-build.json"), check_package(trial, "SeasonObserver")))
    require(identities[0] == identities[1] and results.keys() == {"hill-hold", "hill-spray"}, "Unmatched control")
    match_plume_wind(left, right, 80)
    return results


if __name__ == "__main__":
    if sys.argv[1] == "pollute":
        original, dest = map(Path, sys.argv[2:])
        write_advanced(original, dest, pollute)
        verify_advanced(original, dest, pollute)
    elif sys.argv[1] == "compare":
        print(compare(*map(Path, sys.argv[2:])))
    else:
        print(audit(*map(Path, sys.argv[1:])))
