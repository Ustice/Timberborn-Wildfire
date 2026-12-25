"""Join frame intervals to the material, membership and exposure evidence for each fire step."""
import math
import re
import statistics
import sys
from collections import defaultdict
from pathlib import Path

from dispatch import collection_windows, verify_dispatches
from frame_clock import DAWN, END, summarize
from recording import require

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from body_counts import check_body_counts


def duration(value):
    ms = float(value)
    require(math.isfinite(ms) and ms >= 0, "Invalid stage time")
    return ms


def binding_range(span, total):
    require(span and span.count(",") == 2, "Incomplete binding range")
    first, last, thread = span.split(",")
    begin, end = duration(first), duration(last)
    require(begin <= end <= total and thread in ("caller", "worker"), "Invalid binding range")
    return begin, end, thread


def binding_tail(plan, total, tail, worker):
    """Split time after live checks into reads, gaps and the return from the join."""
    if "native_left" not in plan and "native_right" not in plan:
        return {}
    spans = (plan.get("native_left"), plan.get("native_right"))
    if spans == ("-", "-"):
        require(total == 0 and int(plan.get("plant_parallel", 0)) == 0, "Missing ranges during binding checks")
        return dict(bindingTailRead=0, bindingTailInline=0, bindingTailGap=0, bindingTailReturn=0)

    # The range starts, ends and durations are rounded independently.
    ranges = sorted(binding_range(span, total) for span in spans)
    longest = max(end - begin for begin, end, _ in ranges)
    require(abs(longest - worker) <= .002, "Binding range duration mismatch")
    start = total - tail
    inline = [(begin, end) for begin, end, role in ranges if role == "caller"]
    require(all(begin + .002 >= start for begin, _ in inline), "Caller range overlaps live checks")
    if len(inline) == 2:
        require(inline[0][1] <= inline[1][0], "Overlapping caller ranges")

    # Clip to the tail. Advance the cursor only over time we haven't already counted.
    cursor = start
    read = on_caller = 0
    for begin, end, role in ranges:
        read += max(0, end - max(cursor, begin))
        cursor = max(cursor, end)
        if role == "caller":
            on_caller += max(0, end - max(start, begin))
    return dict(bindingTailRead=read, bindingTailInline=on_caller,
                bindingTailGap=max(0, cursor - start - read), bindingTailReturn=total - cursor)


def binding_costs(plan):
    """The longer managed range can overlap live checks. Count each wall-clock span once."""
    split = ("native_bindings_ms", "native_live_ms", "native_join_tail_ms")
    if not any(key in plan for key in (*split, "native_left", "native_right")):
        if "plant_worker_ms" not in plan:
            return {}
        # Older traces may lack the walk or both inner capture clocks.
        window = plan.get("native_body_walk_ms", plan.get("native_bodies_ms", plan["capture_ms"]))
        worker = duration(plan["plant_worker_ms"])
        require(worker <= duration(window), "Binding worker outside native read")
        return dict(bindingWorker=worker)

    walk = duration(plan.get("native_body_walk_ms", "nan"))
    total, live, tail = (duration(plan.get(key, "nan")) for key in split)
    worker = duration(plan.get("plant_worker_ms", "nan"))
    require(max(worker, live, tail) <= total <= walk and live + tail <= total + .002,
            "Binding checks exceed their enclosing stage")
    return dict(bindingWorker=worker, bindings=total, bindingLive=live, bindingTail=tail,
                walkOutsideBindings=walk - total, **binding_tail(plan, total, tail, worker))


def read_costs(plan):
    """Nested elapsed times for one step. The field worker joins before world assembly."""
    capture, reread = duration(plan["capture_ms"]), duration(plan["reread_ms"])
    costs = dict(capture=capture + reread, plan=duration(plan["membership_ms"]) + duration(plan["plan_ms"]))
    if any(key in plan for key in ("native_bodies_ms", "native_environment_ms", "native_body_walk_ms")):
        bodies = duration(plan.get("native_bodies_ms", "nan"))
        environment = duration(plan.get("native_environment_ms", "nan"))
        require(bodies + environment <= capture + .002, "Inner capture timers exceed capture time")
        costs.update(bodies=bodies, environment=environment)
    if "native_body_walk_ms" in plan:
        walk = duration(plan.get("native_body_walk_ms", "nan"))
        body_verify = duration(plan.get("native_bodies_verify_ms", "nan"))
        environment_verify = duration(plan.get("native_environment_verify_ms", "nan"))
        require(walk <= costs["bodies"] and body_verify + environment_verify <= reread + .002,
                "Native body walk or verification exceeds its enclosing stage")
        costs.update(bodyWalk=walk, bodyAssembly=costs["bodies"] - walk,
                     bodyVerify=body_verify, environmentVerify=environment_verify)
    if "native_field_worker_ms" in plan:
        elapsed = duration(plan["native_field_worker_ms"])
        require(elapsed <= capture + .001, "Field worker outside capture")
        costs["fieldWorker"] = elapsed
        if "environment" in costs:
            window = costs["environment"] + costs.get("bodyWalk", costs["bodies"])
            require(elapsed <= window + .002, "Field worker outside native read")
            costs["fieldOverlapMin"] = max(0, elapsed - costs["environment"])
    costs.update(binding_costs(plan))
    return costs


def layout_costs(group):
    """One dispatch per interval. Preserve collections in the wall and stage samples."""
    # Older recordings lack nested timers. Require complete coverage as soon
    # as one step reports a split. Subtract within each step before grouping.
    grouped = defaultdict(list)
    expected = None
    for row, plan in group:
        costs = read_costs(plan)
        if expected is None:
            expected = costs.keys()
        require(costs.keys() == expected, "Incomplete native timing coverage")
        grouped["reuse" if plan["layout_reused"] == "True" else "rebuild"].append((row, costs))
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


def quiet_refreshes(plans):
    """Count actual material refreshes that a create/delete-only listener would miss."""
    intervals = plans[1:]  # The opening snapshot establishes the listener's baseline.
    quiet = [row for row in intervals if not int(row["member_created"]) and not int(row["member_deleted"])]
    result = {"intervals": len(quiet)}
    for family in ("plants", "buildings", "piles"):
        key = "refreshed_" + family
        if not any(key in row for row in intervals):
            continue  # Older probes did not report every family.
        require(all(0 <= int(row.get(key, -1)) <= int(row["member_count"]) for row in intervals),
                "Incomplete or invalid refresh counts for " + family)
        counts = [int(row[key]) for row in quiet]
        result[family] = {"intervals": sum(n > 0 for n in counts), "rows": sum(counts)}
    return result


def membership(plans):
    """Distinguish native lifetime events from changes in admitted fire owners."""
    check_body_counts(plans, membership=True)
    stats = defaultdict(int)
    families = defaultdict(int)
    grouped = any("member_changes" in p for p in plans)
    streaming = any("rechecked_streamed_plants" in p for p in plans)
    before = None
    for p in plans:
        seed = before is None
        require(p.get("member_seed") == str(seed), "Expected one opening membership sample")
        hits = int(p.get("rechecked_streamed_plants", "-1")) if streaming else 0
        count, created, deleted, added, removed, missed_a, missed_r, checked = (
            int(p.get(key, "-1")) for key in (
                "member_count", "member_created", "member_deleted", "member_added", "member_removed",
                "missed_added", "missed_removed", "native_rechecked_bodies"))
        if grouped:
            changes = [] if p.get("member_changes") == "none" else p.get("member_changes", "").split(",")
            require(all(re.fullmatch(r"[+-][A-Za-z]+", c) for c in changes) and
                    len(changes) == added + removed and sum(c.startswith("+") for c in changes) == added,
                    "Inconsistent membership families")
            for change in changes:
                families[change] += 1
        require(count >= 0 and 0 <= missed_a <= added and 0 <= missed_r <= removed and
                created >= added - missed_a and deleted >= removed - missed_r,
                "Inconsistent native membership events")
        reused = p.get("native_projection_reused")
        require(reused in ("True", "False") and 0 <= hits <= checked and
                (reused == "False" or checked + added + removed == 0),
                "Changed membership or second pass on a reused projection")
        if seed:
            require(created + deleted + added + removed + hits == 0, "Changes before the first observation")
            stats["opening"] = count
        else:
            require(removed <= before and count == before + added - removed, "Unbalanced fuel membership")
            stats["intervals"] += 1
            stats["changed"] += int(added + removed > 0)
            stats["notified"] += int(created + deleted > 0)
            stats["unannounced"] += int(missed_a + missed_r > 0)
            stats["eventOnly"] += int(created + deleted > 0 and added + removed == 0)
            stats["membershipRebuilds"] += int(p["layout_change"] == "Membership")
            if "native_rebuild_tree_pairs" in p:
                stats["rebuildTreePairs"] += int(p["native_rebuild_tree_pairs"])
            stats["fallbackSteps"] += int(hits > 0)
            for key, n in (("created", created), ("deleted", deleted), ("added", added), ("removed", removed),
                           ("missedAdds", missed_a), ("missedRemovals", missed_r), ("fallbackHits", hits)):
                stats[key] += n
        before = count
    require(before is not None, "No membership readings")
    if grouped:
        stats["families"] = dict(families)
    return dict(stats, closing=before, withoutLifetimeEvents=quiet_refreshes(plans))


def stage_total_us(sample):
    # Stage boundaries are consecutive, including extra stages on rebuilds.
    return sum(int(value) for key, value in sample.items() if key.endswith("_us"))


def field_paths(rows, plans, samples, log):
    """A readback may acknowledge a cold edit. Only a simulation kernel proves a solver step."""
    cold = {"wildfire_field_rest": "rest", "wildfire_field_material": "material", "wildfire_field_wetness": "wetness"}
    kernel = "wildfire_timberborn_gpu_dispatch_kernel_completed"
    paths = {}
    first = rows[-1].fire.saved_step + 1
    for line in log.splitlines():
        name, _, details = line.partition(" ")
        if name not in cold and name != kernel:
            continue
        fields = dict(item.split("=", 1) for item in details.split())
        if name == kernel and fields["kernel"] not in ("SimulateChangedFields", "SimulateFullGrid"):
            continue
        tick = int(fields["tick"])
        if first <= tick < first + len(plans):
            require(tick not in paths, f"Duplicate field path at {tick}")
            paths[tick] = cold.get(name, "simulation")
    if not paths:
        return None
    require(len(paths) == len(plans), "Missing field path")
    require(all("settle_us" in sample for sample in samples), "Missing settle timing")

    groups = defaultdict(list)
    for row in rows:
        if row.opportunities != 1:
            continue
        plan, sample = plans[row.step - 1], samples[row.step - 1]
        changes = plan["member_changes"]
        members = "multiple" if "," in changes else changes
        key = (plan["layout_change"], members, paths[int(sample["tick"])])
        groups[key].append((row.ms, stage_total_us(sample), int(sample["settle_us"])))

    result = []
    for (layout, members, path), group in sorted(groups.items()):
        frame, stages, settle = map(statistics.median, zip(*group))
        result.append(dict(layout=layout, members=members, path=path, n=len(group),
                           frameMs=round(frame, 2), stagesMs=stages / 1000, settleMs=settle / 1000))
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
    exposure = "wildfire_timberborn_beaver_field_exposure_sampled"
    if exposure + " " in log:
        samples = events(exposure)
        require(all(s["available"] == "true" for s in samples), "Unavailable exposure reading")
        skipped = [int(s["skipped_bounded_sampling"]) for s in samples]
        result["exposure"] = dict(
            steps=len(samples), sampled=sum(int(s["sampled_beavers"]) for s in samples),
            exposed=sum(int(s["exposed_beavers"]) for s in samples),
            positionSkips=sum(int(s["skipped_no_position_api"]) for s in samples),
            boundedSkips=sum(skipped), partialSteps=sum(n > 0 for n in skipped), worstSkip=max(skipped, default=0))
        if any("settled" in row for row in samples):
            require(all(row.get("settled") in ("True", "False") for row in samples),
                    "Incomplete resident sample source")
            result["exposure"]["settledSteps"] = sum(row["settled"] == "True" for row in samples)
    followup = "wildfire_timberborn_followup_profile"
    if followup + " " in log:
        times = sorted(float(s["beavers_ms"]) for s in events(followup))
        require(all(math.isfinite(t) and t >= 0 for t in times), "Invalid resident timing")
        result["residentFollowupMs"] = dict(
            steps=len(times), median=statistics.median(times), p95=times[math.ceil(.95 * len(times)) - 1],
            peak=times[-1], over50=sum(t >= 50 for t in times))
    if any("member_seed" in p for p in plans):
        result["membership"] = membership(plans)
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
    for label, start, stop in [("all", 0, END + 1), ("morning", DAWN, DAWN + 64)]:
        group = [(r, plans[r.step - 1]) for r in rows if start <= r.last < stop and r.opportunities == 1]
        require(all(p["layout_reused"] in ("True", "False") for _, p in group), "Invalid layout flag")
        result["costs"][label] = layout_costs(group)
        rebuilt = [r for r, p in group if p["layout_reused"] == "False"]
        result[label] = dict(n=len(group), rebuilt=len(rebuilt), slowRebuilt=sum(r.ms >= 100 for r in rebuilt),
                             slowReusedGc=sum(r.ms >= 100 and r.collections > 0 for r, p in group
                                              if p["layout_reused"] == "True"))
    return result
