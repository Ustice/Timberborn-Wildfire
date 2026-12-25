"""Follow the actual alarm, tower water and bucket receipts on the same hillside."""
import re
import sys
from pathlib import Path

from bell_backup import tanks
from bell_crew import duty_steps
from bell_water import audit_water, check_buckets
from check import Reading, check_archive, check_package, digest, player_steps, require
from district import duties, saved_buckets, saved_duty, water_trips, world
from district_weather import match_plume_wind
from incident import PINE, verify_advanced, write_advanced
from mill import stock
from mist_refill import refill_worker, tower_state
from mist_cloud import check_cloud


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
    lines = (trial / "bell-water.txt").read_text().splitlines()
    flow = brigade_water(lines, before, after, (trial / "bell-backup").read_text())
    rows = duties(log)
    pours = water_trips(rows, after, flow=flow)
    shore = sum(origin == "-" for _, origin in flow.pickups)
    if tanks_only:
        require(shore == 0 and flow.tank_throws, "Expected only emergency tank water after the banks closed")
    else:
        require(pours and flow.deposits and shore == len(flow.pickups), "Expected shore suppression and returns")
    return dict(shore=shore, tank=len(flow.pickups) - shore, thrown=len(pours), carrying=len(flow.carried),
                returned=len(flow.credited), unverified=flow.uncredited_returns)


def tower_transfers(log):
    """Group native stock changes by the first fire reading after each change."""
    pending = []
    for line in log.splitlines():
        if line.startswith("HILL transfer="):
            match = re.fullmatch(r"HILL transfer=None water=(\d+)", line)
            require(match, f"Unexpected tower inventory events at {line}")
            pending.append(int(match[1]))
        elif line.startswith("HILL tick="):
            yield line.split()[1].removeprefix("tick="), pending
            pending = []
    require(not pending, "Tower inventory events after final reading")


def verify_sprays(log, samples):
    water, previous = 4, 0
    charges = refills = 0
    for sample, (tick, events) in zip(samples, tower_transfers(log), strict=True):
        require(sample["tick"] == tick, "Mismatched tower reading")
        stock, cloud = int(sample["water"]), int(sample["cloud"])
        require(0 <= stock <= 4, "Invalid tower stock")
        spray = check_cloud(previous, cloud, sample["present"] == "True")
        # A refill and a spray can share a step. A 0 -> 3 reading then
        # needs two receipts in order, the delivery of 4 and a debit of 1.
        expected = []
        added = stock + spray - water
        if added:
            require(water == 0 and 0 < added <= 4, "Unexpected transfer")
            refills += added
            expected.append(added)
        if spray:
            charges += 1
            expected.append(stock)
        require(expected == events, f"Tower payments disagree with inventory events at tick {tick}")
        water, previous = stock, cloud
    return charges, refills


def verify_refill_route(samples, traffic):
    """Check actual outdoor positions even when the previous tile was several steps away."""
    actor = samples[0]["actor"]
    require(all(s["actor"] == actor for s in samples), "Tower operator changed")
    fields = (line.split("\t") for line in traffic)
    rows = [row for row in fields if row[1] == actor]
    require([row[0] for row in rows] == [s["tick"] for s in samples], "Missing operator traffic")
    waits, walks = [], []
    for step, (s, row) in enumerate(zip(samples, rows), 1):
        if s["waiting"] == "True" and s["present"] == "True" and s["water"] == "0":
            waits.append(step)
        if row[6] == "CarryRootBehavior":
            require(row[3] == "Clear", "Operator crossed a hazard during refill")
            walks.append(step)
    require(waits and walks and waits[0] < walks[0], "Missing route warning before pickup")
    # A delivery can pay for a spray before the same step's stock sample.
    delivery = next((step for step, s in enumerate(samples, 1) if step > waits[0]
                     and (s["water"] != "0" or int(s["cloud"]) >> 12 == 2)), None)
    require(delivery and walks[0] < delivery, "No delivery after the route reopened")
    require(samples[-1]["waiting"] == "False", "Route warning did not clear")
    return dict(wait=waits[0], departure=walks[0], delivered=delivery, clear_samples=len(walks))


def return_stores(entities):
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    rack = bell["Id"].replace("-", "")
    stores = tanks(entities)
    stores[rack] = stock(bell, "Wildfire.BucketReturns").get("Water", 0)
    return rack, stores


def store_limits(rack, stores):
    require(len(stores) == 5, "Expected four district tanks and the Fire Bell")
    return {key: 3 if key == rack else 30 for key in stores}


def brigade_water(lines, before, after, mode):
    # Archived dry-on runs watched only tanks. A bucket debit without
    # a matching tank credit cannot prove a deposit at the bell.
    if mode == "dry-on":
        return audit_water(lines, tanks(before), tanks(after), allow_tank=True)
    require(mode == "hill-stores", "Unknown hillside water recording")
    rack, initial = return_stores(before)
    final_rack, closing = return_stores(after)
    require(rack == final_rack, "Fire Bell changed during response")
    flow = audit_water(lines, initial, closing, allow_tank=True, capacities=store_limits(rack, initial))
    require(all(source != rack for _, source in flow.pickups), "Drew emergency water from the Fire Bell")
    # Unlike recall, a volunteer can make several trips in one fire.
    require(flow.uncredited_returns == 0, "Missing immediate storage credit")
    return flow


def recall_buckets(entities, *, allow_delivery):
    carriers = saved_buckets(entities)
    for entity in entities:
        if entity["Id"].replace("-", "") not in carriers:
            continue
        binding = entity["Components"]["Wildfire.BorrowedReturn"]
        require(not binding.get("WardenTank"), "Expected a volunteer bucket, found a Warden tank")
        trip = saved_duty(entity)
        if not trip:
            continue  # The carrier may be waiting for storage during an ordinary job.
        returning = trip["Phase"] == 3 and trip["ReturnOnly"] and not trip["WaterSortie"]
        delivering = trip["Phase"] in (6, 7) and trip["WaterSortie"] and not trip["ReturnOnly"]
        require(returning or (allow_delivery and delivering), "Saved job cannot own this loaded bucket")
    return carriers


def recall_opening(before, settle):
    opening = recall_buckets(before, allow_delivery=not settle)
    rack, initial = return_stores(before)
    limits = store_limits(rack, initial)
    require(all(initial[key] == 30 for key in initial if key != rack),
            "Expected four full district tanks")
    require(opening, "Expected unused water")
    if settle:
        require(initial[rack] == limits[rack], "Expected a full bell")
    else:
        require(0 <= initial[rack] < limits[rack], "Expected space at the bell")
    return opening, rack, initial, limits


def check_waiting(waiting, *, recalled, free_at_bell, stores_full, settle):
    # Each volunteer can return one bucket. At most the overflow can
    # still be waiting after recall, and none after the follow-up reload.
    if waiting:
        require(not settle and stores_full and waiting <= recalled - free_at_bell,
                "Unused water still in transit")


def check_return_steps(samples, ticks, rows, opening):
    require(samples == [str(tick) for tick in ticks], "Missing or out-of-order return observations")
    # The observer visits each worker once per commit and emits changes only.
    # Every bucket already on the worker must appear in the first observation.
    initial = set()
    for tick, changes in duty_steps(rows):
        require(ticks[0] <= tick <= ticks[-1], "Return duty outside the committed window")
        seen = set()
        for _, actor, _, loaded, *_ in changes:
            require(actor not in seen, "Duplicate return duty at one step")
            seen.add(actor)
            if tick == ticks[0] and loaded == "True":
                initial.add(actor)
    require(initial == opening, "First return observation differs from saved buckets")


def check_return_duty(rows):
    # A bucket can remain assigned while its carrier waits for tank space.
    # Only an active trip should own Timberborn's executor.
    for _, _, phase, loaded, owned, bound, *_ in rows:
        require(loaded in ("True", "False") and loaded == bound, "Return assignment disagrees with cargo")
        if loaded == "True":
            require(phase in ("Idle", "Returning", "ApproachingFire", "AwaitingApplication"),
                    "Unexpected duty for a loaded bucket")
        require(owned == ("False" if phase == "Idle" else "True"),
                "Brigade executor ownership disagrees with duty phase")


def check_released(credits, after):
    pending = set(credits)
    for entity in after:
        actor = entity["Id"].replace("-", "")
        if actor in pending:
            require(not saved_duty(entity), "Deposited water but kept the brigade executor")
            pending.remove(actor)
    require(not pending, "Missing recalled worker")


def recall(trial, source, end, log, settle, ticks):
    before, after = (world(save)["Entities"] for save in (source, end))
    opening, rack, initial, limits = recall_opening(before, settle)
    final_rack, closing = return_stores(after)
    require(rack == final_rack, "Fire Bell changed during recall")
    require(not any(e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers") for e in after),
            "Expected withdrawal of workplace permission")
    lines = (trial / "bell-water.txt").read_text().splitlines()
    flow = audit_water(lines, initial, closing, allow_tank=False, capacities=limits, loaded_workers=opening)
    rows = duties(log)
    # Older archives sampled on rendered updates and still prove receipts.
    samples = trial / "return-steps.txt"
    if samples.exists():
        check_return_steps(samples.read_text().splitlines(), ticks, rows, opening)
    check_return_duty(rows)
    check_buckets(flow, rows, [])
    require(not flow.pickups and flow.opening == opening and not flow.throws, "New duty after recall")
    require(flow.carried.keys() == recall_buckets(after, allow_delivery=False), "Saved water missing or duplicated")
    credits = flow.single_returns()
    require(credits.keys() == opening - flow.carried.keys(), "Missing storage receipt")
    check_released(credits, after)
    received = sum(credit.tank == rack for credit in credits.values())
    require(settle or received, "Missing bell fallback")
    check_waiting(len(flow.carried), recalled=len(opening), free_at_bell=limits[rack] - initial[rack],
                  stores_full=closing == limits, settle=settle)
    return dict(recovered=len(credits), bell=received, tanks=len(credits) - received, waiting=len(flow.carried))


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
    if mode in ("hill-recall", "hill-settle"):
        require(len(ticks) == (240 if mode == "hill-settle" else 80), "Incomplete return window")
        return recall(trial, source, end, log, mode == "hill-settle", ticks)
    route = mode in ("hill-route", "hill-route-tank")
    require((route or mode in ("hill-hold", "hill-spray", "hill-tank")) and tower_state(source) == (4, 0, 0),
            "Wrong starting tower")
    samples = [dict(item.split("=") for item in line.split()[1:]) for line in log.splitlines()
               if line.startswith("HILL tick=")]
    require(len(samples) == (160 if route else 80) and [int(s["tick"]) for s in samples] == ticks, "Missing street sample")
    charges, refills = verify_sprays(log, samples)
    hold = mode == "hill-hold"
    require((charges == 0) == hold, "Unexpected reserve behavior")
    final = int(samples[-1]["water"]), int(samples[-1]["cloud"]), 200 if hold else 0
    require(tower_state(end) == final, "Tower save mismatch")
    if route:
        require(refill_worker(source, False) == refill_worker(end, False), "Tower assignment changed across saves")
        print("Tower refill", verify_refill_route(samples, (trial / "traffic.tsv").read_text().splitlines()))
    buckets = check_bell(trial, source, end, log, mode.endswith("-tank"))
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
    if sys.argv[1] == "opening":
        recall_opening(world(Path(sys.argv[2]))["Entities"], sys.argv[3] == "settle")
    elif sys.argv[1] == "pollute":
        original, dest = map(Path, sys.argv[2:])
        write_advanced(original, dest, pollute)
        verify_advanced(original, dest, pollute)
    elif sys.argv[1] == "compare":
        print(compare(*map(Path, sys.argv[2:])))
    else:
        print(audit(*map(Path, sys.argv[1:])))
