"""Audit reuse against full simulator reads in an archived diagnostic colony replay."""
import argparse
from pathlib import Path

from check import check_archive, require, tick_samples


def audit(log, opening, closing):
    require(closing > opening >= 0, "Empty or invalid diagnostic window")
    # Planning reads the settled field *before* each step. Ash uses the result.
    plans = tick_samples(log, "wildfire_settled_plan_verified", opening - 1, closing - 1)
    ash = tick_samples(log, "wildfire_ash_sync_profile", opening, closing)
    tick_samples(log, "wildfire_owned_runtime_profile", opening, closing)
    for rows, key in ((plans, "reused"), (ash, "settled")):
        require(all(row.get(key) in ("True", "False") for row in rows), "Missing reuse decision")
    observations = {int(line.split()[1].removeprefix("tick=")) for line in log.splitlines()
                    if line.startswith("wildfire_settled_observation_verified ")}
    safety = len(observations.intersection(range(opening + 1, closing + 1)))
    reused = sum(plan["reused"] == "True" for plan in plans)
    transport = sum(row["settled"] == "True" for row in ash)
    require(min(reused, transport, safety) > 0, "No verified reuse on at least one path")
    return dict(steps=len(plans), reused_plans=reused, fresh_plans=len(plans) - reused,
                ash_checks=transport, safety_ticks=safety)


def audit_residents(log, opening, closing):
    require(closing > opening >= 0, "Empty comparison window")
    require(not any(error in log for error in ("Resident projection mismatch", "Resident population differs",
                                               "beaver_field_behavior_dispatch_failed")), "Resident sampling failed")
    rows = tick_samples(log, "wildfire_resident_projection", opening, closing)
    counts = [int(row["checked"]) for row in rows]
    require(min(counts) > 0, "No resident samples")
    return dict(steps=len(rows), checks=sum(counts), peak=max(counts))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("opening", type=int)
    parser.add_argument("closing", type=int)
    parser.add_argument("--residents", action="store_true", help="Require paired resident checks every step")
    args = parser.parse_args()
    check_archive(args.trial)
    log = (args.trial / "game.log").read_text()
    print(audit(log, args.opening, args.closing))
    if args.residents:
        print(audit_residents(log, args.opening, args.closing))
