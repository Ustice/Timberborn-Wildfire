"""Audit one resident through the day 216 tainted burn without exporting identity."""
import base64
import sys
from collections import defaultdict
from statistics import median
from pathlib import Path
from uuid import UUID

from check import require, tick_samples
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


def verify(trial):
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
    require(residents(trial / "fire-607.timber").get(actor) == (2, 4, 606, 8, 1, 0), "Choking record mismatch")
    require(residents(trial / "end.timber").get(actor, ())[3:] == (0, 0, 0), "Exposure did not clear")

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
                writes.append((tick, fields["action"], float(fields["baseline"]), float(fields["actual"])))
    require(writes == [(600, "CoughingWorkSlowdown", 1.2, .6), (603, "CoughingWorkSlowdown", 1.2, .6),
                       (606, "ChokingWorkSlowdown", 1.2, .3)], "Unexpected native speed sequence")
    for i, tick in enumerate(range(597, 607, 3), 1):
        row = behavior[tick - 523]
        require(row["tracked_beavers"] == "1" and int(row["toxic_smoke_exposure_accumulated_samples"]) == 2 * i,
                "Unexpected initial dose or worker count")
    final = behavior[-1]
    require(all(final[k] == "0" for k in ("unsupported_decisions", "failed_decisions", "fire_heat_decisions_applied")),
            "Unexpected injury or missing response")
    require(final["smoke_choking_slowdowns_recovered"] == "1", "Expected a single choking recovery")
    report_updates(trial, log)
    print("One adult, native worker writes", writes, "exposure cleared by dawn")


if __name__ == "__main__":
    verify(Path(sys.argv[1]))
