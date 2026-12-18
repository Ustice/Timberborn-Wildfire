"""Measure verified water reads alongside body events in one private replay."""
import argparse
from pathlib import Path
from statistics import median

from changes import summarize as body_summary
from check import check_archive, require

BODY = "wildfire_change_probe "
WATER = "wildfire_water_probe "
FIELDS = {"tick", "comparable", "changed", "soil", "liquid", "wet", "arrivals",
          "pending", "commands", "soil_us", "water_us"}


def read(line):
    pairs = [pair.split("=", 1) for pair in line.split()[1:]]
    row = {key: int(value) for key, value in pairs}
    require(len(row) == len(pairs) and min(row.values()) >= 0, "Invalid observation")
    return row


def summarize(log, samples):
    body_summary(log, samples)
    rows = [line for line in log.splitlines() if line.startswith((BODY, WATER))]
    require(len(rows) == 2 * samples, "Missing or extra water reading")
    water = []
    quiet = quiet_changes = quiet_commands = quiet_pending = 0
    for first, second in zip(rows[::2], rows[1::2]):
        require(first.startswith(BODY) and second.startswith(WATER), "Unpaired observation")
        body, row = read(first), read(second)
        require("candidates" in body and FIELDS <= row.keys(), "Incomplete paired observation")
        require(row["tick"] > 0 and (not water or row["tick"] == water[-1]["tick"] + 1),
                "Water readings must cover consecutive dispatches")
        require(row["arrivals"] <= row["wet"] and row["changed"] <= row["comparable"] <= 1,
                "Invalid water coverage")
        if not water:
            require(not row["comparable"], "No previous baseline at startup")
        elif row["comparable"]:
            require(row["changed"] or row["liquid"] == water[-1]["liquid"],
                    "Undetected exposed liquid change")
            if not (body["added"] or body["removed"] or body["candidates"]):
                quiet += 1
                quiet_changes += row["changed"]
                quiet_commands += int(row["commands"] > 0)
                quiet_pending += int(row["pending"] > 0)
        water.append(row)

    # Exclude startup from timings only. The first command list is also checked.
    durations = [row["soil_us"] + row["water_us"] for row in water[1:]]
    measured = ["plan_us" in row for row in water]
    require(all(measured) or not any(measured), "Incomplete sparse plan timing")
    combined = [duration + row["plan_us"] for duration, row in zip(durations, water[1:])] if all(measured) else []
    return dict(samples=samples, comparable=sum(row["comparable"] for row in water),
                changes=sum(row["changed"] for row in water), quiet=quiet, quiet_changes=quiet_changes,
                quiet_commands=quiet_commands, quiet_pending=quiet_pending,
                wet_arrivals=sum(row["arrivals"] for row in water),
                pending=sum(row["pending"] for row in water),
                commands=sum(row["commands"] for row in water),
                nonempty=sum(row["commands"] > 0 for row in water),
                soil=sum(row["soil"] for row in water), wet=sum(row["wet"] for row in water),
                median_read_us=median(durations), median_read_plan_us=median(combined) if combined else None)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("samples", type=int)
    args = parser.parse_args()
    check_archive(args.trial)
    print(summarize((args.trial / "game.log").read_text(), args.samples))
