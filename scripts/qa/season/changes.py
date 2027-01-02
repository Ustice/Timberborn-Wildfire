"""Compare event notifications with complete observations. Never infer unchanged state from silence."""
import argparse
from collections import Counter
from pathlib import Path

from check import check_archive, require


BATCH = {"queued", "polled", "crossings", "unbound", "candidates", "uncovered", "sample_us"}


def check_batch(row, previous):
    require(BATCH <= row.keys(), "Incomplete event batch")
    polled, queued = row["polled"], row["queued"]
    extra = row["crossings"] + row["unbound"]
    require(extra <= polled and polled + queued <= previous, "Invalid tree polling coverage")
    candidates, uncovered = row["candidates"], row["uncovered"]
    require(candidates == queued + extra, "Invalid event batch size")
    require(0 <= row["changed"] - uncovered <= candidates and uncovered <= previous - candidates,
            "Inconsistent candidate coverage")


def summarize(log, samples):
    rows = [dict((k, int(v)) for k, v in (pair.split("=", 1) for pair in line.split()[1:]))
            for line in log.splitlines() if line.startswith("wildfire_change_probe ")]
    require(samples >= 2 and len(rows) == samples, "Expected initial observation and complete follow-up samples")
    totals = Counter()
    batches = any(BATCH.intersection(row) for row in rows)
    previous = 0
    for index, row in enumerate(rows, 1):
        require(row["sample"] == index and min(row.values()) >= 0, "Invalid observation sequence")
        retained = previous - row["removed"]
        require(retained == row["bodies"] - row["added"], "Inconsistent native membership")
        notified = row["notified"]
        changed, missed = row["changed"], row["missed"]
        growth, silent = row["growth_only"], row["silent_growth"]
        require(missed <= changed and silent <= growth, "More missed changes than observations")
        require(changed - missed + growth - silent <= notified <= retained - missed - silent,
                "Notification count inconsistent with observed changes")
        if batches:
            check_batch(row, previous)
            if index > 1:
                totals.update({key: row[key] for key in BATCH})
                totals["uncovered_intervals"] += int(row["uncovered"] > 0)
        previous = row["bodies"]
        if index == 1:
            continue  # Attaching listeners is not a change.
        totals.update(retained=retained, arrivals=row["added"], removals=row["removed"], notified=notified,
                      changed=changed, missed=missed, growth_only=growth, silent_growth=silent,
                      missed_intervals=int(missed > 0))
    return dict(totals)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("samples", type=int)
    args = parser.parse_args()
    check_archive(args.trial)
    print(summarize((args.trial / "game.log").read_text(), args.samples))
