"""Check a private colony trace for missed fire steps and false idle decisions."""
import argparse
import math
from pathlib import Path

from check import check_archive, require, tick_samples

REST = "wildfire_field_rest"
PROOF = "wildfire_field_rest_verified"
WETNESS = "wildfire_field_wetness"
WETNESS_PROOF = "wildfire_field_wetness_verified"
MATERIAL = "wildfire_field_material"
MATERIAL_PROOF = "wildfire_field_material_verified"
KERNEL = "wildfire_timberborn_gpu_dispatch_kernel_completed"


def plant_stream(profiles):
    """Separate checks on accepted walks from work discarded by fallback."""
    keys = ("streamed_plants", "notified_plants", "inspected_plants")
    if not any(key in row for row in profiles for key in keys):
        return None
    accepted = [0, 0, 0]
    fallback = 0
    paired = 0
    for row in profiles:
        counts = [int(row.get(key, "-1")) for key in keys]
        require(min(counts) >= 0, "Missing or invalid plant stream counters")
        require(row["native_projection_reused"] in ("True", "False"), "Invalid projection flag")
        if row["native_projection_reused"] == "False":
            # A late failure can discard a checked prefix before membership changes.
            fallback += counts[0]
            continue
        plants = int(row["native_paired_plants"])
        require(sum(counts) <= plants, "Streamed, notified and inspected plants must be disjoint")
        paired += plants
        for i, count in enumerate(counts):
            accepted[i] += count
    return dict(paired=paired, reused=accepted[0], notified=accepted[1], inspected=accepted[2],
                fallback_hits=fallback)


def damage_workers(profiles):
    """Pair worker duration with concurrent projection and registry time, in milliseconds."""
    if not any("worker_ms" in row or "overlap_ms" in row for row in profiles):
        return None
    jobs = []
    for row in profiles:
        work = float(row.get("worker_ms", "-1"))
        overlap = float(row.get("overlap_ms", "-1"))
        require(math.isfinite(work) and 0 <= overlap <= work, "Invalid damage worker interval")
        guarded = row["native_pure_plan"] == "True" and row["layout_reused"] == "False"
        require((work > 0) == guarded, "Expected a worker only for a guarded rebuild")
        if guarded:
            jobs.append((work, overlap))
    return jobs


def audit(log, opening, closing, verify=False):
    ticks = range(opening + 1, closing + 1)
    require(len(ticks), "Expected a nonempty dispatch window")
    published = tick_samples(log, "wildfire_timberborn_dispatch_completed", opening, closing)
    profiles = tick_samples(log, "wildfire_owned_runtime_profile", opening, closing)
    confirmations = any("native_confirmed_bodies" in p for p in profiles)
    confirmed = 0
    rest, proof, kernel, active = set(), set(), set(), set()
    water, verified_water, applied = set(), set(), set()
    counts, materials = {}, {}
    groups = {REST: rest, PROOF: proof, WETNESS: water, WETNESS_PROOF: verified_water,
              MATERIAL: water, MATERIAL_PROOF: verified_water,
              KERNEL: kernel, "INCIDENT": active}
    for line in log.splitlines():
        event, _, details = line.partition(" ")
        if event not in groups:
            continue
        row = dict(word.split("=", 1) for word in details.split())
        tick = int(row["tick"])
        if tick not in ticks:
            continue
        if event == KERNEL and row["kernel"] not in ("SimulateFullGrid", "SimulateChangedFields"):
            if row["kernel"] in ("ApplyExternalChanges", "ApplyChangedFields"):
                require(tick not in applied, "Duplicate input kernel")
                applied.add(tick)
            continue
        if event in (MATERIAL, MATERIAL_PROOF):
            materials[tick] = int(row["materials"])
            require(materials[tick] > 0, "Empty material batch")
        if event in (WETNESS, WETNESS_PROOF, MATERIAL, MATERIAL_PROOF):
            counts[tick] = int(row["count"])
            require(counts[tick] >= (0 if tick in materials else 1), "Invalid wetness batch")
        if event == "INCIDENT" and not any(int(row[key]) for key in ("heat", "flames", "smoke")):
            continue
        require(tick not in groups[event], f"Duplicate {event} at {tick}")
        groups[event].add(tick)

    require(len(rest) + len(water) + len(kernel) == len(ticks) and rest | water | kernel == set(ticks),
            "Expected exactly one field path per tick")
    if verify:
        require(proof and not rest and not water, "Verification must run the full shader every step")
    else:
        require(rest and not proof and not verified_water, "Expected a timing build with stationary fields")
    quiet = proof | rest
    wet = water | verified_water
    require(not quiet & wet and wet <= applied and not quiet & applied, "Incorrect wetness input dispatch")
    require(not (quiet | wet) & active, "An active field took a cold path")
    pure = 0
    unchanged = 0
    for tick, step, plan in zip(ticks, published, profiles):
        if tick in quiet:
            require(int(step["delta_count"]) == 0, "Stationary field changed")
        if tick in wet:
            require(int(step["delta_count"]) == counts[tick], "Missing or extra wetness delta")
        if tick in materials:
            requests = sum(int(plan[k]) for k in ("water_enter", "water_leave", "water_class_changed",
                                                  "other_baseline", "owner_requests"))
            require(requests == materials[tick], "Material edit differs from planned requests")
        if plan.get("stationary_reconciled") == "True":
            require(tick - 1 in rest and plan["layout_reused"] == plan["history_reused"] == "True",
                    "Reused a material decision without an uninterrupted rest")
            unchanged += 1
        require(plan["native_pure_plan"] in ("True", "False"), "Missing native check decision")
        matched = plan["native_pure_plan"] == "True"
        mixed = plan.get("native_mixed_plan", "False") == "True"
        require(not mixed or matched and plan["native_projection_reused"] == "False" and
                int(plan["native_bodies_reused"]) > 0, "Invalid mixed capture")
        if confirmations:
            count = int(plan.get("native_confirmed_bodies", "-1"))
            require(0 <= count <= (int(plan["native_bodies_reused"]) if mixed else 0),
                    "Invalid number of confirmed mixed bindings")
            confirmed += count
        if matched:
            require(mixed or plan["native_projection_reused"] == "True",
                    "Unmatched native world used the short check")
            pure += 1
        require(plan["native_full_audit"] == str(verify or not matched), "Unexpected native audit policy")
    require(pure > 0, "No matched native plans")
    jobs = damage_workers(profiles)
    return dict(plant_stream=plant_stream(profiles), damage_workers=len(jobs) if jobs is not None else None,
                overlapped=sum(overlap > 0 for _, overlap in jobs) if jobs is not None else None,
                steps=len(ticks), stationary=len(rest), shader=len(kernel),
                verified_predictions=len(proof), matched_plans=pure, unchanged_material=unchanged,
                wetness=len(water - materials.keys()), verified_wetness=len(verified_water - materials.keys()),
                material=len(water & materials.keys()), verified_material=len(verified_water & materials.keys()),
                material_cells=sum(materials.values()), wetness_deltas=sum(counts.values()),
                active_samples=len(active), confirmed_bodies=confirmed if confirmations else None)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("opening", type=int)
    parser.add_argument("closing", type=int)
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    check_archive(args.trial)
    print(audit((args.trial / "game.log").read_text(), args.opening, args.closing, args.verify))
