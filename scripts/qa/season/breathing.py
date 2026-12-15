"""Audit one resident through the day 216 tainted burn without exporting identity."""
import base64
import argparse
import math
from collections import defaultdict
from itertools import groupby
from statistics import median
from pathlib import Path
from uuid import UUID

from check import Reading, require, tick_samples
from proximity import classify
from frames import intervals
from windshift import world


def residents(file):
    save = world(file)
    adults = {UUID(e["Id"]) for e in save["Entities"] if e["Template"] == "BeaverAdult"}
    records = {}
    for row in save["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines():
        if not row.startswith("BEAVER\t"):
            continue
        _, encoded, *fields = row.split("\t")
        key = UUID(base64.b64decode(encoded, validate=True).decode())
        require(key not in records, "Duplicate respiratory record")
        if key in adults:
            records[key] = tuple(map(int, fields[:6]))
    return records


def check_neighbor(file, actor):
    save = world(file)
    resident, = (e["Components"] for e in save["Entities"] if UUID(e["Id"]) == actor)
    counts = classify(Reading(file, 128).cells, 128, resident["Character"]["Position"])
    require(counts["nearby_only"] == 1, "Expected a neighboring flame outside the occupied cells")
    needs = resident["NeedManager"]["Needs"]
    require(not any(n["Name"] == "Injury" and n["Points"] != 0 for n in needs), "Unexpected native Injury")
    doses = save["Singletons"]["WildfireRuntime"].get("FlameContacts", "")
    require(actor.hex not in doses.split("/")[1::2], "Nearby flame counted as direct contact")
    x, y, z = (math.floor(resident["Character"]["Position"][axis]) for axis in "XZY")
    return x + 128 * (y + 128 * z)


def check_warnings(log, cell):
    # This particular worker stays beside the five oaks. The fresh fire
    # should remain visible through the cough. Choking takes priority.
    bound = None
    reactions = []
    for line in log.splitlines():
        if line.startswith("wildfire_timberborn_player_fire_alert_focus_ready "):
            bound = int(line.split("cell_index=")[1].split()[0])
        if not line.startswith("wildfire_timberborn_player_fire_alert_updated "):
            continue
        fields = dict(pair.split("=", 1) for pair in line.partition(' message=')[0].split()[2:])
        tick = int(fields["tick"])
        if 597 <= tick <= 609 and fields["classes"] == "beaverdangerdeath":
            sent = fields["notification_sent"] == "true"
            require(fields["focus_cell_index"] == str(cell) and fields["source_events"] == "1",
                    "Expected one new reaction at the worker's position")
            require(fields["presentation_failures"] == "0" and (not sent or bound == cell),
                    "Smoke alert missing its native focus action")
            reactions.append((tick, sent))
        bound = None
    require(reactions == [(600, False), (606, True)], "Unexpected smoke warning or repeated slowdown")


def report_updates(trial, log):
    rows = intervals((trial / "frames.tsv").read_text(), log, 522, 982)
    costs = tick_samples(log, "wildfire_stage_cost", 522, 982)
    # The observer sees only the last fire state if several steps ran in a frame.
    counts = {}
    for line in log.splitlines():
        if line.startswith("INCIDENT "):
            fields = dict(pair.split("=") for pair in line.split()[1:])
            tick = int(fields["tick"])
            require(tick not in counts, "Duplicate incident reading")
            counts[tick] = int(fields["flames"])
    groups = defaultdict(list)
    tick = 522
    for row in rows:
        tick += row.steps
        if row.capture or row.steps > 1:
            continue
        if not row.steps:
            groups["between"].append((row.ms,))
            continue
        require(tick in counts, "Missing flame count for one-step update")
        cost = costs[tick - 523]
        reads = (int(cost["capture_us"]) + int(cost["reread_us"])) / 1000
        groups["flames" if counts[tick] else "no flames"].append((row.ms, row.dispatch_ms, reads))
    for key, samples in groups.items():
        print(key, len(samples), "median ms (update, optional dispatch and reads)",
              [round(median(values), 2) for values in zip(*samples)])


def worker_rows(log, resumed, actor):
    rows = []
    target = .3 if resumed else None
    applied = recovered = 0
    for line in log.splitlines():
        # Projection verification disables stage tracing. The restart trial
        # has one choking adult, so dispatch totals identify each change.
        if resumed and line.startswith("wildfire_timberborn_beaver_field_behavior_dispatched "):
            fields = dict(pair.split("=") for pair in line.split()[1:])
            counts = int(fields["smoke_choking_slowdowns_applied"]), int(fields["smoke_choking_slowdowns_recovered"])
            if counts != (applied, recovered):
                if not applied:
                    require(fields["tick"] == "609", "Unexpected first decision after the saved cooldown")
                require(counts in ((applied + 1, recovered), (applied, recovered + 1)), "Ambiguous smoke action")
                target = .3 if counts[0] > applied else 1.2
                applied, recovered = counts
        elif not resumed and line.startswith("wildfire_smoke_speed "):
            fields = dict(pair.split("=") for pair in line.split()[1:])
            if "id" in fields and UUID(fields["id"]) != actor:
                continue
            action = fields["action"]
            target = {"CoughingWorkSlowdown": .6, "ChokingWorkSlowdown": .3, "Recovered": 1.2}[action]
        elif line.startswith("SMOKE_TICK "):
            row = dict(pair.split("=", 1) for pair in line.split()[1:])
            require(round(float(row["bonus"]), 5) == target, "Native bonus disagrees with smoke action")
            rows.append(row)
    return rows


def check_worker(log, actor, resumed=False, length=192):
    rows = worker_rows(log, resumed, actor)
    require([int(r["elapsed"]) for r in rows] == list(range(length)), "Incomplete worker trace")
    require(all(UUID(r["id"]) == actor for r in rows), "Different worker")

    def sequence(key):
        return [(speed, len(list(group))) for speed, group in groupby(round(float(r[key]), 5) for r in rows)]

    worker = sequence("worker")
    bonus = sequence("bonus")
    # At the edge of the plume a worker can get a second dose after a brief clear interval.
    stages = [speed for speed, _ in bonus]
    start = [.3, 1.2] if resumed else [.6, .3, 1.2]
    require(stages[:len(start)] == start and stages[-1] == 1.2, "Missing smoke slowdown or recovery")
    # The worker field starts at 1 on load until its first native update.
    observed = worker
    if resumed and worker[0] == (1., 1):
        observed = observed[1:]
    if not resumed and observed[0][0] == 1.2:
        observed = observed[1:]
    require([speed for speed, _ in observed] == stages, "Worker failed to follow smoke and recovery")
    require(all(n >= 2 for _, n in observed), "Speed did not last across native ticks")
    for previous, current in zip(rows, rows[1:]):
        value = round(float(current["worker"]), 5)
        require(value in (round(float(previous["bonus"]), 5), round(float(current["bonus"]), 5)),
                "Native worker lagged the bonus by more than one tick")
    print("Worker speed and native tick counts", worker, "bonus", bonus)
    return worker


def check_recoveries(log, final):
    # Each bonus belongs to one worker. Other residents may enter the plume
    # while the original subject is still choking.
    active = {}
    recovered = {"ChokingWorkSlowdown": 0, "CoughingWorkSlowdown": 0}
    for line in log.splitlines():
        if not line.startswith("wildfire_smoke_speed "):
            continue
        fields = dict(pair.split("=") for pair in line.split()[1:])
        key, action = UUID(fields["id"]), fields["action"]
        if action == "Recovered":
            require(key in active, "Unmatched smoke recovery")
            recovered[active.pop(key)] += 1
        else:
            require(action in recovered, "Unexpected bonus")
            active[key] = action
    require(not active, "Smoke penalties still active at dawn")
    for stage in ("Choking", "Coughing"):
        require(recovered[stage + "WorkSlowdown"] == int(final[f"smoke_{stage.lower()}_slowdowns_recovered"]),
                "Recovery count mismatch")


def check_decay(before, after, steps):
    require(before and after and before[4:] == after[4:] == (0, 0), "Resident still exposed")
    require(before[:3] == after[:3] and after[3] == max(0, before[3] - steps), "Incorrect residual smoke decay")


def verify(trial, worker_only=False, warnings=False):
    log = (trial / "game.log").read_text()
    prefix = "wildfire_timberborn_beaver_field_"
    exposures = tick_samples(log, prefix + "exposure_sampled", 522, 982)
    behavior = tick_samples(log, prefix + "behavior_dispatched", 522, 982)
    first = exposures[597 - 523]
    require(all(first[k] == "1" for k in ("exposed_beavers", "burn_cells", "toxic_cells", "respiratory_cells")),
            "Missing mixed contact")
    opening = residents(trial / "fire-597.timber")
    require(list(opening.values()) == [(2, 1, 597, 2, 1, 0)], "Expected one exposed adult")
    actor = next(iter(opening))
    sites = {check_neighbor(trial / f"fire-{tick}.timber", actor) for tick in (597, 607)}
    if warnings:
        require(len(sites) == 1, "Worker moved between the two checkpoints")
        check_warnings(log, sites.pop())
    require(residents(trial / "fire-607.timber").get(actor) == (2, 4, 606, 8, 1, 0), "Choking record mismatch")
    # The bonus clears immediately. A long exposure can leave a dose at
    # dawn. Check its exact decay over the last 35 clear steps.
    dawn = residents(trial / "end.timber").get(actor)
    check_decay(residents(trial / "fire-947.timber").get(actor), dawn, 982 - 947)

    writes = []
    tick = None
    for line in log.splitlines():
        if line.startswith(prefix + "exposure_sampled "):
            tick = int(line.split("tick=")[1].split()[0])
        elif line.startswith(prefix + "behavior_dispatched "):
            tick = None
        elif line.startswith("wildfire_smoke_speed "):
            require(tick is not None, "Unexpected worker readback")
            fields = dict(pair.split("=") for pair in line.split()[1:])
            if 597 <= tick <= 606:
                writes.append((tick, fields["action"], float(fields["baseline"]), round(float(fields["actual"]), 5)))
    require(writes == [(600, "CoughingWorkSlowdown", 1.2, .6), (603, "CoughingWorkSlowdown", 1.2, .6),
                       (606, "ChokingWorkSlowdown", 1.2, .3)], "Unexpected native speed sequence")
    for i, tick in enumerate(range(597, 607, 3), 1):
        row = behavior[tick - 523]
        require(row["tracked_beavers"] == "1" and int(row["toxic_smoke_exposure_accumulated_samples"]) == 2 * i,
                "Unexpected initial dose or worker count")
    final = behavior[-1]
    require(all(final[k] == "0" for k in ("unsupported_decisions", "failed_decisions", "fire_heat_decisions_applied")),
            "Unexpected visual heat action or missing smoke response")
    watched = (trial / "watch-smoke-speed").exists()
    require(watched or not worker_only, "Missing independent worker trace")
    tagged = any(line.startswith("wildfire_smoke_speed ") and " id=" in line for line in log.splitlines())
    if tagged:
        check_recoveries(log, final)
        if watched:
            check_worker(log, actor, length=600)
    else:
        recoveries = 1
        if watched:
            sequence = check_worker(log, actor)
            recoveries = sum(speed == 1.2 for speed, _ in sequence[1:])
        require(int(final["smoke_choking_slowdowns_recovered"]) == recoveries, "Choking recovery count mismatch")
    if not worker_only:
        report_updates(trial, log)
    print("First adult, native speed readings", writes, "penalty cleared, residual dose", dawn[3])


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("trial", type=Path)
    parser.add_argument("--worker-only", action="store_true", help="Audit native ticks without frame timing")
    parser.add_argument("--warnings", action="store_true", help="Check warning transitions and native focus binding")
    args = parser.parse_args()
    verify(args.trial, args.worker_only, args.warnings)
