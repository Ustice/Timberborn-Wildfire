"""Join frame intervals to the material, membership and exposure evidence for each fire step."""
import math
import statistics
import sys
from collections import defaultdict
from pathlib import Path

from dispatch import collection_windows, verify_dispatches
from frame_clock import DAWN, END, summarize
from native_read_costs import read_costs as read_costs, validate_reads
from recording import require

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from body_counts import check_body_counts, projection_kind
from native_membership import membership
from exposure_counts import EXPOSURE_EVENT, exposure_counts


def layout_costs(group):
    """One dispatch per interval. Preserve collections in the wall and stage samples."""
    return grouped_costs(("reuse" if reading.reused else "rebuild", row, reading.costs)
                         for row, reading in group)


def grouped_costs(entries):
    grouped = defaultdict(list)
    for kind, row, costs in entries:
        grouped[kind].append((row, costs))
    result = {}
    for kind, selected in grouped.items():
        rows, samples = zip(*selected)
        stages = {key: round(statistics.median(s[key] for s in samples), 2) for key in samples[0]}
        result[kind] = dict(intervals=summarize(rows), medianMs=stages)
    return result


def preparation(plans):
    """Only newly published cell maps count toward the fraction prepared early."""
    if not any("fuel_ready" in p for p in plans):
        return None
    samples = defaultdict(list)
    totals = dict(slices=0, totalUs=0, peakUs=0)
    for p in plans:
        ready, rows, count, peak, duration = (int(p.get(key, "-1")) for key in
            ("fuel_ready", "fuel_rows", "fuel_slices", "slice_peak_us", "slice_total_us"))
        require(0 <= ready <= rows and count >= 0 and 0 <= peak <= duration and
                (count > 0 or duration == 0) and duration <= (peak + 1) * count,
                "Invalid preparation counters")
        require(p.get("fuel_replaced") in ("True", "False") and p.get("layout_reused") in ("True", "False"),
                "Missing map status")
        totals["slices"] += count
        totals["peakUs"] = max(totals["peakUs"], peak)
        totals["totalUs"] += duration
        if p["fuel_replaced"] == "True":
            samples["update" if p["layout_reused"] == "True" else "rebuild"].append((ready, rows))

    for key, pairs in samples.items():
        totals[key] = dict(n=len(pairs), done=sum(a == b for a, b in pairs),
                           ready=sum(a for a, _ in pairs), rows=sum(b for _, b in pairs))
    return totals


def stage_total_us(sample):
    # Stage boundaries are consecutive, including extra stages on rebuilds.
    return sum(int(value) for key, value in sample.items() if key.endswith("_us"))


def field_events(log, first, stop):
    """A cold material edit can use either a direct upload or a shader readback."""
    cold = {"wildfire_field_rest": "rest", "wildfire_field_material": "material", "wildfire_field_wetness": "wetness"}
    transfer = {"wildfire_initial_upload": "initialUpload", "wildfire_timberborn_gpu_readback_completed": "deltaReadback"}
    kernel = "wildfire_timberborn_gpu_dispatch_kernel_completed"
    paths, transfers = {}, {}
    for line in log.splitlines():
        name, _, details = line.partition(" ")
        if name not in cold and name not in transfer and name != kernel:
            continue
        fields = dict(item.split("=", 1) for item in details.split())
        if name == kernel and fields["kernel"] not in ("SimulateChangedFields", "SimulateFullGrid"):
            continue
        tick = int(fields["tick"])
        if not first <= tick < stop:
            continue
        if name in transfer:
            require(tick not in transfers, f"Duplicate field transfer at {tick}")
            transfers[tick] = transfer[name]
        else:
            require(tick not in paths, f"Duplicate field path at {tick}")
            paths[tick] = cold.get(name, "simulation")

    if not paths:
        return {}
    require(len(paths) == stop - first, "Missing field path")
    for tick, mode in transfers.items():
        if mode == "initialUpload":
            require(paths[tick] == "material", f"Unexpected initial transfer at {tick}")
        else:
            require(paths[tick] != "rest", f"Unexpected readback transfer at rest at {tick}")

    # Wetness edits and solver steps also read deltas. Only split material edits.
    return {tick: (path, transfers.get(tick, "unknown") if path == "material" else None)
            for tick, path in paths.items()}


def field_paths(rows, plans, samples, log):
    first = rows[-1].fire.saved_step + 1
    paths = field_events(log, first, first + len(plans))
    if not paths:
        return None
    require(all("settle_us" in sample for sample in samples), "Missing settle timing")

    groups = defaultdict(list)
    for row in rows:
        if row.opportunities != 1:
            continue
        plan, sample = plans[row.step - 1], samples[row.step - 1]
        changes = plan["member_changes"]
        members = "multiple" if "," in changes else changes
        key = (plan["layout_change"], members, *paths[int(sample["tick"])])
        groups[key].append((row.ms, stage_total_us(sample), int(sample["settle_us"])))

    result = []
    for (layout, members, path, mode), group in sorted(groups.items()):
        frame, stages, settle = map(statistics.median, zip(*group))
        entry = dict(layout=layout, members=members, path=path, n=len(group),
                     frameMs=round(frame, 2), stagesMs=stages / 1000, settleMs=settle / 1000)
        if mode:
            entry["transfer"] = mode
        result.append(entry)
    return result


def stage_report(rows, plans, samples):
    """Timing includes all steps. Heap estimates need a single step and no collection in the full interval."""
    clean = {r.fire.saved_step + r.step for r in rows if r.opportunities == 1 and r.collections == 0
             and int(plans[r.step - 1].get("gc_collections", 0)) == 0}
    times, totals, heap = {}, {}, {}
    for reused, label in [("True", "reuse"), ("False", "rebuild")]:
        group = [sample for plan, sample in zip(plans, samples) if plan["layout_reused"] == reused]
        if not group:
            continue
        keys = sorted(k[:-3] for k in group[0] if k.endswith("_us"))
        require(keys and all(sorted(k[:-3] for k in row if k.endswith("_us")) == keys for row in group) and
                all(int(row[k + "_us"]) >= 0 for row in group for k in keys), "Incomplete stage timing")
        split = {"reconcile", "index_wait", "index_check"}
        if split.intersection(keys):
            require(label == "rebuild" and split.issubset(keys) and "index" in keys and "handoff" not in keys,
                    "Incomplete or overlapping index timings")
        totals[label] = statistics.median(map(stage_total_us, group)) / 1000
        times[label] = {k: statistics.median(int(row[k + "_us"]) for row in group) / 1000 for k in keys}
        require(all(sorted(k[:-5] for k in row if k.endswith("_heap")) == keys for row in group),
                "Incomplete stage heap samples")
        net = [{k: int(row[k + "_heap"]) / 1024 for k in keys} for row in group if int(row["tick"]) in clean]
        if net:
            heap[label] = dict(n=len(net), total=statistics.median(sum(r.values()) for r in net),
                               stages={k: statistics.median(r[k] for r in net) for k in keys})
    return dict(stageMedianMs=times, stageTotalMedianMs=totals, medianNetHeapKiB=heap)


def frame_scan(plans):
    """Rendered frames can run between steps. Counters start with the simulator."""
    cells, elapsed = 0, 0.0
    for plan in plans:
        current = int(plan.get("frame_scan_cells", -1))
        ms = float(plan.get("frame_scan_ms", -1))
        require(current >= cells and math.isfinite(ms) and ms >= elapsed, "Invalid cumulative material scan")
        cells, elapsed = current, ms
    return dict(cells=cells, elapsedMs=elapsed)


def rebuild_counts(rows, log):
    """Replay diagnostic excerpts without requiring a complete trial folder."""
    before = log.partition("BASELINE complete ticks=")[0]
    durations = verify_dispatches(rows, before) if "wildfire_timberborn_dispatch_completed " in before else []
    return fuel_report(rows, before, durations)


def exposure_report(samples):
    counts = [exposure_counts(row) for row in samples]
    skipped = [c.bounded_skips for c in counts]
    result = dict(steps=len(counts), sampled=sum(c.sampled for c in counts),
                  exposed=sum(c.exposed for c in counts), positionSkips=sum(c.position_skips for c in counts),
                  boundedSkips=sum(skipped), partialSteps=sum(n > 0 for n in skipped), worstSkip=max(skipped, default=0))
    if any("settled" in row for row in samples):
        require(all(row.get("settled") in ("True", "False") for row in samples),
                "Incomplete resident sample source")
        result["settledSteps"] = sum(row["settled"] == "True" for row in samples)
    return result


def fuel_report(rows, log, durations):
    """Join accepted plans only when a single step can explain the interval."""
    first = rows[-1].fire.saved_step + 1
    stop = first + rows[-1].step

    def events(name):
        samples = [dict(item.split("=", 1) for item in line.split()[1:])
                   for line in log.splitlines() if line.startswith(name + " ")]
        samples = [s for s in samples if int(s["tick"]) < stop]
        require([int(s["tick"]) for s in samples] == list(range(first, stop)), "Missing " + name)
        return samples

    plans = events("wildfire_owned_runtime_profile")
    changes = events("wildfire_timberborn_delta_consumer_completed")
    result = dict(ignitions=sum(int(s["started_burning"]) for s in changes), costs={})
    if any("gc_collections" in p for p in plans):
        result["collectionWindows"] = collection_windows(rows, plans, durations)
    if any("frame_scan_cells" in p or "frame_scan_ms" in p for p in plans):
        result["frameScan"] = frame_scan(plans)
    if EXPOSURE_EVENT + " " in log:
        result["exposure"] = exposure_report(events(EXPOSURE_EVENT))
    followup = "wildfire_timberborn_followup_profile"
    if followup + " " in log:
        times = sorted(float(s["beavers_ms"]) for s in events(followup))
        require(all(math.isfinite(t) and t >= 0 for t in times), "Invalid resident timing")
        result["residentFollowupMs"] = dict(
            steps=len(times), median=statistics.median(times), p95=times[math.ceil(.95 * len(times)) - 1],
            peak=times[-1], over50=sum(t >= 50 for t in times))
    if any("member_seed" in p for p in plans):
        result["membership"] = membership(plans)
    else:
        check_body_counts(plans)
    if "wildfire_stage_cost " in log:
        samples = events("wildfire_stage_cost")
        result.update(stage_report(rows, plans, samples))
        if "families" in result.get("membership", {}) and any("settle_us" in s for s in samples):
            paths = field_paths(rows, plans, samples, log)
            if paths is not None:
                result["fieldPaths"] = paths
    slices = preparation(plans)
    if slices is not None:
        result["preparation"] = slices
    # Validate every step, even when multiple dispatches share a frame.
    # Only one-to-one intervals can contribute to the layout comparison.
    measured = validate_reads(plans)
    if plans and "native_refreshed_bodies" in plans[0]:
        result["projectionCosts"] = {}
    for label, start, stop in [("all", 0, END + 1), ("morning", DAWN, DAWN + 64)]:
        group = [(r, measured[r.step - 1]) for r in rows if start <= r.last < stop and r.opportunities == 1]
        result["costs"][label] = layout_costs(group)
        if "projectionCosts" in result:
            result["projectionCosts"][label] = grouped_costs(
                (projection_kind(plans[row.step - 1]), row, reading.costs) for row, reading in group)
        rebuilt = [r for r, reading in group if not reading.reused]
        result[label] = dict(n=len(group), rebuilt=len(rebuilt), slowRebuilt=sum(r.ms >= 100 for r in rebuilt),
                             slowReusedGc=sum(r.ms >= 100 and r.collections > 0 for r, reading in group
                                              if reading.reused))
    return result
