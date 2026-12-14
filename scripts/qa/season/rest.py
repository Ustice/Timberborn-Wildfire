"""Check a private colony trace for missed fire steps and false idle decisions."""
import argparse
from pathlib import Path

from check import check_archive, require, tick_samples

REST = "wildfire_field_rest"
PROOF = "wildfire_field_rest_verified"
KERNEL = "wildfire_timberborn_gpu_dispatch_kernel_completed"


def audit(log, opening, closing, verify=False):
    ticks = range(opening + 1, closing + 1)
    require(len(ticks), "Expected a nonempty dispatch window")
    published = tick_samples(log, "wildfire_timberborn_dispatch_completed", opening, closing)
    profiles = tick_samples(log, "wildfire_owned_runtime_profile", opening, closing)
    rest, proof, kernel, active = set(), set(), set(), set()
    groups = {REST: rest, PROOF: proof, KERNEL: kernel, "INCIDENT": active}
    for line in log.splitlines():
        event, _, details = line.partition(" ")
        if event not in groups:
            continue
        row = dict(word.split("=", 1) for word in details.split())
        tick = int(row["tick"])
        if tick not in ticks or event == KERNEL and row["kernel"] != "SimulateFullGrid":
            continue
        if event == "INCIDENT" and not any(int(row[key]) for key in ("heat", "flames", "smoke")):
            continue
        require(tick not in groups[event], f"Duplicate {event} at {tick}")
        groups[event].add(tick)

    require(not rest & kernel and rest | kernel == set(ticks), "Expected exactly one field path per tick")
    if verify:
        require(proof and not rest, "Verification must run the shader even for stationary fields")
    else:
        require(rest and not proof, "Expected a timing build with stationary fields")
    quiet = proof | rest
    require(not quiet & active, "An active field was classified as stationary")
    pure = 0
    unchanged = 0
    for tick, step, plan in zip(ticks, published, profiles):
        if tick in quiet:
            require(int(step["delta_count"]) == 0, "Stationary field changed")
        if plan.get("stationary_reconciled") == "True":
            require(tick - 1 in rest and plan["layout_reused"] == plan["history_reused"] == "True",
                    "Reused a material decision without an uninterrupted rest")
            unchanged += 1
        require(plan["native_pure_plan"] in ("True", "False"), "Missing native check decision")
        matched = plan["native_pure_plan"] == "True"
        mixed = plan.get("native_mixed_plan", "False") == "True"
        require(not mixed or matched and plan["native_projection_reused"] == "False" and
                int(plan["native_bodies_reused"]) > 0, "Invalid mixed capture")
        if matched:
            require(mixed or plan["native_projection_reused"] == "True",
                    "Unmatched native world used the short check")
            pure += 1
        require(plan["native_full_audit"] == str(verify or not matched), "Unexpected native audit policy")
    require(pure > 0, "No matched native plans")
    return dict(steps=len(ticks), stationary=len(rest), shader=len(kernel),
                verified_predictions=len(proof), matched_plans=pure, unchanged_material=unchanged,
                active_samples=len(active))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("opening", type=int)
    parser.add_argument("closing", type=int)
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    check_archive(args.trial)
    print(audit((args.trial / "game.log").read_text(), args.opening, args.closing, args.verify))
