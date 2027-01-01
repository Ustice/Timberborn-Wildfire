"""Compare a staffed Fire Bell with and without workplace participation."""
import json
import re
import sys
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
from zipfile import ZipFile

from bell_water import check_buckets
from damage import tree_damage
from delivery import compare_deliveries
from pond import check_intake_cells, excavation, intake_trips, trial_site
from timber import compare_timber
from incident import PINE, Reading, audit, checkpoints, digest, require, scenario, timeline, trip_timing, wind


def world(file):
    with ZipFile(file) as archive:
        return json.loads(archive.read("world.json"))


def workplaces(entities):
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    staff = [e["Id"] for e in entities if e["Components"].get("Worker", {}).get("Workplace") == bell["Id"]]
    flags = {e["Id"]: e["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"]
             for e in entities if e["Id"] != bell["Id"] and "Wildfire.FireBrigadeWorkplace" in e["Components"]}
    require(len(flags) == 13 and len(staff) == 1, "Expected staffed district")
    return bell, staff, flags


def duties(log):
    rows, outcomes = observed_duties(log)
    if outcomes:
        print("observed bucket bypasses", dict(outcomes))
    return rows


def observed_duties(log):
    # Several observations can share one fire tick. Follow log order through
    # the first empty bucket. water_trips independently checks each receipt.
    rows, states, pending, outcomes = [], {}, set(), Counter()
    for match in re.finditer(r"^(DUTY |BYPASS )(.*)$", log, re.M):
        if match[1] == "BYPASS ":
            entry = re.fullmatch(r"tick=\d+ actor=([0-9a-f]{32})", match[2])
            require(entry, "Unreadable bypass")
            actor = entry[1]
            require(actor not in pending and states.get(actor) == ("ApproachingFire", "True", "True", "True"),
                    "Bypass without a newly loaded, assigned volunteer")
            pending.add(actor)
            continue
        transition = re.match(r"tick=(\d+) actor=([0-9a-f]{32}) phase=(\w+) loaded=(\w+) owned=(\w+) "
                              r"bound=(\w+) applied=(\S+) abort=(\S+) escape=(\w+)", match[2])
        require(transition, "Unreadable duty transition")
        row = transition.groups()
        rows.append(row)
        actor = row[1]
        states[actor] = row[2:6]
        if actor in pending and row[3] == "False":
            pending.remove(actor)
            # Only stock callbacks distinguish a deposit from a handoff.
            outcomes["emptied without throwing" if row[6] == "-" else "applied"] += 1
    if pending:
        outcomes["still loaded"] = len(pending)
    return rows, outcomes


def saved_duty(entity):
    """An active trip needs the worker's own behavior to restore its executor."""
    components = entity["Components"]
    manager = components.get("BehaviorManager", {})
    trip = components.get("Wildfire.BorrowedDutyExecutor")
    running = manager.get("RunningExecutorId") == "BorrowedDutyExecutor"
    if trip is None and not running:
        return {}
    require(trip and running, "Saved duty and running executor disagree")
    require(manager.get("RunningBehavior") == entity["Id"] + ":BorrowedDutyBehavior",
            "Saved duty belongs to the wrong behavior")
    require(manager.get("ReturnToBehavior") is False, "Saved duty would bypass urgent needs on return")
    return trip


def saved_buckets(entities):
    saved = set()
    for entity in entities:
        c = entity["Components"]
        goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
        bound = c.get("Wildfire.BorrowedReturn", {}).get("Assigned", False)
        trip = saved_duty(entity)
        if not goods and not trip.get("Phase"):
            require(not bound, "Idle volunteer saved an empty return assignment")
        if goods:
            require(goods == [{"Good": "Water", "Amount": 1}] and bound, "Unbound water in save")
            saved.add(entity["Id"].replace("-", ""))
    return saved


def volunteer_buckets(entities, *, allow_delivery):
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


def water_trips(rows, entities, *, ignition=PINE.hit, handoffs=(), opening=(), flow=None):
    if flow is not None:
        require(not handoffs and not opening, "Use the ledger's handoffs and opening buckets")
        handoffs, opening = flow.handoffs, flow.opening
    short_returns = set()
    # Match phase transitions rather than counting rendered frames. A loaded
    # return can go idle while waiting for room and then resume the same trip.
    carried = set(opening)
    previous = {}
    pours, returns, fills = [], [], []
    # The observer can visit the recipient before the sender. Both changes
    # must still occur in the same step, with no application on either side.
    sent = {(move.tick, move.sender) for move in handoffs}
    received = {(move.tick, move.receiver) for move in handoffs}
    waiting = set()
    require(len(sent | received) == 2 * len(handoffs), "Repeated actor in a handoff step")
    for tick, actor, phase, loaded, owned, bound, point, abort, _ in rows:
        step = int(tick) - ignition
        event = int(tick), actor
        # A saved bucket can be on the way, at the throwing stop or returning to storage.
        if actor in carried and actor not in previous:
            require(phase in ("ApproachingFire", "AwaitingApplication", "Returning") and
                    loaded == owned == bound == "True" and point == "-", "Missing saved shore bucket")
        # A recalled volunteer may never fill a bucket. Its return binding
        # must still lapse before it becomes eligible for another assignment.
        if phase == "Idle" and loaded == "False":
            require(bound == "False", "Idle volunteer still assigned an empty bucket")
        if loaded == "True":
            require(bound == "True", "Missing return destination")
            if actor not in carried:
                # At a defended bank the next observed state after pickup can
                # already be a full bucket waiting for its application receipt.
                at_bank = phase == "AwaitingApplication" and previous.get(actor) == "AwaitingCredit"
                require((phase == "ApproachingFire" or at_bank) and owned == "True", "Unobserved pickup")
                carried.add(actor)
                if event in received:
                    require(actor in waiting and point == abort == "-", "Receiver was not waiting")
                    received.remove(event)
                else:
                    fills.append(step)
        elif actor in carried:
            require(bound == "False", "Still bound after consuming or depositing")
            if event in sent:
                require(previous[actor] == "ApproachingFire" and phase == "Returning" and
                        owned == "True" and point == abort == "-", "Invalid handoff departure")
                sent.remove(event)
            elif point == "-":
                # When the target closes beside a tank, cancellation and
                # delivery may both finish between two fire observations.
                if (previous[actor] == "ApproachingFire" and phase == "Idle" and
                        owned == "False" and abort == "target_unusable"):
                    short_returns.add(event)
                else:
                    require(previous[actor] == "Returning", "Lost a bucket without a return")
                returns.append(step)
            else:
                # Arrival and commit can occur between observations. AppliedAt is
                # written only after native consumption and a successful commit.
                require(previous[actor] in ("AwaitingApplication", "ApproachingFire") and phase == "Returning" and
                        re.fullmatch(r"\d+,\d+,\d+", point) and
                        owned == "True" and abort == "-", "Invalid application receipt")
                pours.append((step, point))
            carried.remove(actor)
        if handoffs:
            waiting.discard(actor)
            if phase == "AtPoint" and loaded == "False" and owned == bound == "True" and point == abort == "-":
                waiting.add(actor)
        previous[actor] = phase
    require(not carried.difference(previous), "Unobserved saved shore bucket")
    require(not sent and not received, "Missing handoff duty transition")
    saved = saved_buckets(entities)
    require(carried == saved, "Return cargo disagrees with dawn save")
    credited = check_buckets(flow, rows, pours) if flow is not None else set()
    require(short_returns <= credited, "Lost a bucket without a return")
    print("water", "fills", fills, "applications", pours, "returns", returns, "retained", len(saved))
    return pours


def tree_outcomes(folder, start, end, log, start_tick):
    # A persisted damage record alone cannot prove death, cutting or loss of logs.
    def trees(entities):
        return {e["Id"]: e for e in entities if e["Template"] in ("Birch", "Oak", "Pine")}

    def dead(tree):
        return tree["Components"].get("LivingNaturalResource", {}).get("IsDead", False)

    before, after = trees(start), trees(end["Entities"])
    hits = tree_damage(end["Singletons"]["WildfireRuntime"])
    damage = {key for key, hit in hits.items() if hit.points and hit.last_damaged_tick > start_tick}
    require(damage <= before.keys(), "Unexpected tree outside starting cohort")
    deaths = re.findall(r"^wildfire_timberborn_tree_killed_by_fire stable_id=tree_cuttable:entity:([a-f0-9-]+) ", log, re.M)
    require(len(deaths) == len(set(deaths)) == log.count("wildfire_timberborn_tree_killed_by_fire "),
            "Unreadable or duplicate death receipt")
    newly_dead = {k for k in before.keys() & after.keys() if not dead(before[k]) and dead(after[k])}
    require(set(deaths) <= newly_dead | (before.keys() - after.keys()), "Fire death missing at dawn")
    compare_timber(folder, before, after, damage, deaths)
    print("trees", "damaged", len(damage), "already dead", sum(dead(before[k]) for k in damage),
          "newly dead", len(newly_dead), "removed", len(before.keys() - after.keys()),
          "confirmed fire deaths", Counter(before[k]["Template"] for k in deaths))
    return set(deaths), {k for k in before.keys() & after.keys() if not dead(after[k])}


@dataclass
class District:
    setup: tuple
    deaths: set[str]
    alive: set[str]
    flames: dict[int, int]
    pours: list[tuple[int, str]]


def district(folder, mode):
    require((folder/"district").read_text() == mode and scenario(folder) == PINE, "Wrong district trial")
    audit(folder)
    log = (folder/"game.log").read_text().split("SEASON finished day=81")[0]
    expected = 13 if mode in ("volunteers", "prepared") else 0
    require(f"DISTRICT mode={mode} workplaces=13 opted={expected}" in log, "Unexpected participation")
    if (folder/"hold-wind").exists():
        initial = wind(folder/"copy"/(folder.name+".timber"))
        require(initial["NextWindChangeTime"] == 81.25 and
                all(wind(folder/file) == initial for file in ["opening.timber", *checkpoints(folder)]),
                "Wind changed before dawn")
    start = world(folder/PINE.checkpoints[0])["Entities"]
    end = world(folder/"end.timber")
    bell, staff, flags = workplaces(start)
    # The timber census is taken at load. A forester may remove a tree
    # during the 30 quiet steps before the natural pine ignition.
    opening = world(folder/"opening.timber")["Entities"] if mode == "prepared" else start
    deaths, alive = tree_outcomes(folder, opening, end, log, PINE.hit)
    require(sum(flags.values()) == expected, "Opt-in mismatch")
    rows = duties(log)
    pours = water_trips(rows, end["Entities"])
    if (folder/"bell-watch").exists():
        from bell_watch import check_call, check_paths, check_returns
        check_call(log, expected, rows, pours, prepared=mode == "prepared")
        if (folder/"fire-cells.bin").exists():
            check_paths(folder, log, start)
            check_returns(folder, log, rows)
    if (folder/"pond").exists():
        pond = (folder/"pond").read_text()
        excavation(folder, pond, log, world)
        intake_trips(log, rows, end["Entities"], trial_site(pond))
    if not expected:
        require(all(phase == "Idle" and loaded == bound == "False" and point == "-"
                    for _, _, phase, loaded, _, bound, point, _, _ in rows), "Borrowed without permission")
    observed = {t - PINE.hit: row[0] for t, row in timeline(log, PINE).items() if t >= PINE.hit}
    print(mode, "peak observed", max(observed.items(), key=lambda sample: sample[1]), "last observed flame",
          max(t for t, n in observed.items() if n), "phases", Counter(row[2] for row in rows))
    return District((bell, staff, flags.keys()), deaths, alive, observed, pours)


def with_dawn(folder, spread):
    dawn = Reading(folder/"end.timber")
    end = dawn.tick - PINE.hit
    flames = sum(1 for word in dawn.cells if word >> 13)
    require(spread.get(end, flames) == flames, "Terminal count disagrees with dawn")
    return end, {**spread, end: flames}


def compare_spread(control, prepared, baseline, volunteers):
    # Only the actual save can supply an unrendered terminal step.
    end, left = with_dawn(control, baseline.flames)
    other_end, right = with_dawn(prepared, volunteers.flames)
    require(end == other_end, "Different dawn steps")
    if left.keys() != right.keys() or left.keys() != set(range(end+1)):
        print("incomplete frames, skipping cumulative fire exposure")
        return
    first = next((step for step in range(end+1) if left[step] != right[step]), None)
    print("first differing flame count", first, "burning cell-steps", sum(left.values()), sum(right.values()))


def station_setup(result, from_dawn):
    if not from_dawn:
        return result.setup
    # Construction assigns a fresh entity ID on each copy. Worker and
    # donor IDs must still be identical to compare the two preparations.
    bell, staff, donors = result.setup
    return bell["Template"], bell["Components"]["BlockObject"], staff, donors


def compare(control, prepared):
    control_mode = "protected"
    dry = wet = None
    if (control/"pond").exists() or (prepared/"pond").exists():
        dry = (control/"pond").read_text()
        wet = (prepared/"pond").read_text()
        if dry != wet:
            require((dry, wet) in {("empty", "filled"), ("stairs-empty", "stairs"), ("path-empty", "path"), ("crossing-empty", "crossing")},
                    "Compare a dry site with the same filled site")
            control_mode = "volunteers"
    from_dawn = (prepared/"district").read_text() == "prepared"
    if from_dawn:
        require(control_mode == "volunteers" and wet in ("path", "crossing"),
                "Compare the same basin prepared empty and filled")
        require((control/"hill-bridge").exists() == (prepared/"hill-bridge").exists(), "Different crossings")
        for file in ("Scripts/Wildfire.Timberborn.dll", "Scripts/Wildfire.Core.dll", "ComputeShaders/wildfire_compute_mac"):
            require(digest(control/"probe"/file) == digest(prepared/"probe"/file), "Different " + file)
    baseline = district(control, "prepared" if from_dawn else control_mode)
    volunteers = district(prepared, "prepared" if from_dawn else "volunteers")
    require(station_setup(baseline, from_dawn) == station_setup(volunteers, from_dawn),
            "Different keeper, stations or workplaces")
    require(digest(control/"copy"/(control.name+".timber")) == digest(prepared/"copy"/(prepared.name+".timber")),
            "Different input saves")
    require(trip_timing(control) == trip_timing(prepared), "Different clocks")
    require((control/"hold-wind").exists() == (prepared/"hold-wind").exists(), "Mixed wind schedules")
    compare_deliveries(control, prepared, baseline.flames, volunteers.flames, volunteers.pours)
    compare_spread(control, prepared, baseline, volunteers)
    lost_a, alive_a = baseline.deaths, baseline.alive
    lost_b, alive_b = volunteers.deaths, volunteers.alive
    print("fire deaths in both", len(lost_a & lost_b),
          "killed in first and alive in second", len(lost_a & alive_b),
          "alive in first and killed in second", len(alive_a & lost_b),
          "unmatched", len(lost_a - lost_b - alive_b), len(lost_b - lost_a - alive_a))
    divergent_wind = False
    for name in checkpoints(control):
        a, b = control/name, prepared/name
        left, right = Reading(a), Reading(b)
        if control_mode == "protected" and (control/"hold-wind").exists():
            check_intake_cells(world(b)["Entities"], left, right)
        match = left.cells == right.cells and left.air == right.air
        if name == PINE.checkpoints[0]:
            require(match and wind(a) == wind(b), "Different starting field or wind")
        same_wind = wind(a) == wind(b)
        if not same_wind and not divergent_wind:
            print("Wind differs at", name, "so tree losses cannot isolate the brigade effect.")
            divergent_wind = True
        print(name, "same field", match, "same wind", same_wind, "burning",
              sum(bool(v >> 13) for v in left.cells), sum(bool(v >> 13) for v in right.cells))


if __name__ == "__main__":
    if len(sys.argv) == 2:
        trial = Path(sys.argv[1])
        mode = (trial/"district").read_text()
        require(mode in ("protected", "volunteers", "prepared") and (trial/"timber-opening.csv").is_file()
                and (trial/"timber-end.csv").is_file(), "Expected paired run with timber census")
        district(trial, mode)
    else:
        compare(*map(Path, sys.argv[1:]))
