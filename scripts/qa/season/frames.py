"""Pair consecutive game updates with the Wildfire work they enclosed. Private trials only."""
import argparse
import math
import statistics
from bisect import bisect_right
from collections import Counter, defaultdict
from pathlib import Path
from typing import NamedTuple, Optional

from check import require, tick_samples
from body_counts import check_body_counts, projection_kind


class Interval(NamedTuple):
    ms: float
    steps: int
    dispatch_ms: float
    collections: int
    capture: int


def quiet_dispatches(trace, log, start, end):
    """Quiet trials flush one row per completed step after recording the final frame."""
    require("wildfire_timberborn_dispatch_completed " not in log and
            "wildfire_timberborn_runtime_dispatched " not in log and
            "wildfire_owned_runtime_profile " not in log and "wildfire_stage_cost " not in log,
            "Mixed verbose and quiet dispatches")
    header, *lines = trace.splitlines()
    require(header == "tick\tupdate\telapsed_ms" and end > start, "Invalid quiet trace")
    rows = [(int(tick), int(update), float(ms)) for tick, update, ms in
            (line.split("\t") for line in lines)]
    require([tick for tick, _, _ in rows] == list(range(start + 1, end + 1)) and
            all(update > 0 and math.isfinite(ms) and ms >= 0 for _, update, ms in rows),
            "Invalid or incomplete quiet dispatches")
    return rows


def intervals(trace, log, start, end, *, quiet=None):
    require(end > start, "Empty tick range")
    if quiet is None:
        events = tick_samples(log, "wildfire_timberborn_dispatch_completed", start, end)
        times = [float(event["elapsed_ms"]) for event in events]
    else:
        times = [ms for _, _, ms in quiet_dispatches(quiet, log, start, end)]
    require(all(math.isfinite(t) and t >= 0 for t in times), "Invalid dispatch duration")

    header, *lines = trace.splitlines()
    label, frequency = header.split("\t")
    hz = int(frequency)
    require(label == "frequency" and hz > 0 and len(lines) >= 2, "Missing frame trace")
    samples = [tuple(map(int, line.split("\t"))) for line in lines]
    require(all(len(row) == 5 and min(row) >= 0 and row[4] <= 3 for row in samples), "Invalid frame")
    require(samples[0][2] == samples[0][4] == 0 and samples[-1][2] == len(times),
            "Trace must cover the entire dispatch window")

    result = []
    for previous, current in zip(samples, samples[1:]):
        frame, timestamp, revision, gc, capture = current
        require(frame == previous[0] + 1 and timestamp > previous[1], "Discontinuous frame trace")
        require(revision >= previous[2] and gc >= previous[3], "Counters moved backwards")
        elapsed = (timestamp - previous[1]) * 1000 / hz
        steps = revision - previous[2]
        dispatch = sum(times[previous[2]:revision])
        # Runtime reports milliseconds rounded to three decimal places per step.
        require(dispatch <= elapsed + steps * .0005, "Dispatch time exceeds its enclosing interval")
        result.append(Interval(elapsed, steps, dispatch, gc - previous[3], capture))
    return result


class StepTime(NamedTuple):
    update_ms: float
    dispatch_ms: float
    other_fire_ms: float
    remainder_ms: float
    collected: bool
    survey_ms: Optional[float]


def step_times(rows, steps, followups):
    """Pair whole intervals with all profiled phases, separating the first dispatch.

    Captures and multiple steps advance the cursor but cannot be assigned to a
    single step. The remainder includes host work, waits and unprofiled mod work.
    """
    require(sum(r.steps for r in rows) == len(steps) == len(followups), "Incomplete step profiles")
    surveys = sum("qa_gatherer_ms" in post for post in followups)
    require(surveys in (0, len(followups)), "Partial Gatherer Flag survey timings")
    index = 0
    groups = defaultdict(list)
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture:
            continue
        step, post = steps[index - 1], followups[index - 1]
        require(float(step["dispatch_ms"]) == row.dispatch_ms, "Dispatch profile mismatch")
        phases = [float(step[k]) for k in ("prepare_ms", "delivery_ms")]
        phases.extend(float(post[k]) for k in ("ash_sync_ms", "ash_effects_ms", "beavers_ms", "completed_events_ms"))
        require(all(math.isfinite(ms) and ms >= 0 for ms in phases), "Invalid step timing")
        # ash_effects_ms encloses the QA range survey. Older recordings
        # measure only their sum, so never assume the survey took no time.
        survey = None
        if surveys:
            survey = float(post["qa_gatherer_ms"])
            require(0 <= survey <= float(post["ash_effects_ms"]), "Invalid Gatherer Flag survey timing")
        other = math.fsum(phases)
        remaining = row.ms - row.dispatch_ms - other
        # Seven independent durations rounded to the nearest microsecond.
        require(remaining >= -.0035, "Profiled phases exceed update")
        groups["opening" if index == 1 else "later"].append(
            StepTime(row.ms, row.dispatch_ms, other - (survey or 0), max(0, remaining), bool(row.collections), survey))
    return groups


def report_steps(groups):
    for phase, samples in groups.items():
        maximum = max(samples, key=lambda s: s.update_ms)
        surveys = [s.survey_ms for s in samples if s.survey_ms is not None]
        detail = f"median QA survey ms={statistics.median(surveys):.2f}" if surveys else "QA survey not separated"
        print(f"Single step {phase}  n={len(samples)}  {detail}  median measured fire ms="
              f"{statistics.median(s.dispatch_ms + s.other_fire_ms for s in samples):.2f}  "
              f"median remaining ms={statistics.median(s.remainder_ms for s in samples):.2f}  "
              f">=200ms={sum(s.update_ms >= 200 for s in samples)}  "
              f"longest ms={maximum.update_ms:.2f}  longest GC interval={maximum.collected}")


def spacing(rows):
    """Time between the ends of step intervals. Never bridge a capture request."""
    gaps = []
    since = None
    for row in rows:
        if row.capture:
            since = None
            continue
        if since is not None:
            since += row.ms
        if row.steps:
            if since is not None:
                gaps.append(since)
            since = 0
    return gaps


THRESHOLDS_MS = (25, 50, 100, 150, 200, 250)


def histogram(rows):
    """Only aggregate counts leave the private trial. Rows separate quiet updates and fire work."""
    bins = [[0] * (len(THRESHOLDS_MS) + 1) for _ in range(2)]
    for row in rows:
        if not row.capture:
            bins[int(row.steps > 0)][bisect_right(THRESHOLDS_MS, row.ms)] += 1
    return bins


def long_updates(rows, minimum_ms=200):
    """Count update gaps during fire work and simultaneous collections. No causal inference."""
    ordinary = [row for row in rows if row.steps and not row.capture]
    long = [row for row in ordinary if row.ms >= minimum_ms]
    return len(ordinary), len(long), sum(bool(row.collections) for row in long)


def excess_ms(rows, budget_ms):
    """Time beyond a per-update allowance, counted once even if two fire steps share an update."""
    require(math.isfinite(budget_ms) and budget_ms >= 0, "Invalid update budget")
    return math.fsum(row.ms - budget_ms for row in rows
                     if row.steps and not row.capture and row.ms > budget_ms)


class PlanTiming(NamedTuple):
    update_ms: float
    dispatch_ms: float
    planning_ms: float
    membership_ms: Optional[float]

    @property
    def combined_ms(self):
        # Eligibility can move between the two stages. Compare the sum for
        # each step, never the sum of two independent medians.
        return None if self.membership_ms is None else self.membership_ms + self.planning_ms


def plan_groups(rows, plans):
    """Only isolated steps can be paired unambiguously with a collection interval."""
    require(sum(row.steps for row in rows) == len(plans), "Missing lifecycle timings")
    index = 0
    groups = defaultdict(list)
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture:
            continue
        plan = plans[index - 1]
        reason = plan["layout_change"]
        duration = float(plan["plan_ms"])
        require(math.isfinite(duration) and 0 <= duration <= row.dispatch_ms + .001,
                "Invalid planning time")
        require(plan["layout_reused"] == str(reason == "None"), "Inconsistent layout reuse")
        membership = float(plan["membership_ms"]) if "membership_ms" in plan else None
        timing = PlanTiming(row.ms, row.dispatch_ms, duration, membership)
        if membership is not None:
            require(math.isfinite(membership) and membership >= 0 and timing.combined_ms <= row.dispatch_ms + .002,
                    "Invalid combined membership and planning time")
        groups[reason, bool(row.collections)].append(timing)
    return groups


def material_groups(rows, plans):
    """Classify static handoffs, independently of dynamic wetness or smoke."""
    require(sum(row.steps for row in rows) == len(plans), "Missing material samples")
    groups = defaultdict(list)
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture:
            continue
        plan = plans[index - 1]
        counts = [int(plan[key]) for key in ("water_enter", "water_leave", "water_class_changed",
                                             "other_baseline", "owner_requests")]
        require(min(counts) >= 0, "Negative material request count")
        water = sum(counts[:3])
        other = sum(counts[3:])
        refresh = plan["refreshed_baseline"]
        require(refresh in ("True", "False"), "Unknown baseline refresh")
        if water:
            reason = "mixed" if other else "water only"
        elif other:
            reason = "other handoffs"
        else:
            reason = "refresh without handoff" if refresh == "True" else "no handoff"
        groups[reason].append((row, water))
    return groups


def rebuild_summary(rows, plans):
    """Count single-step rebuilds, including those with garbage collection.

    A request refers to a changed cell with a prior or incoming owner. It
    does not count entities, and excludes changes between unowned materials.
    """
    require(sum(row.steps for row in rows) == len(plans), "Incomplete material plans")
    has_baseline = any("baseline_reused" in plan for plan in plans)
    rebuilds = []
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture:
            continue
        plan = plans[index - 1]
        require(plan["layout_reused"] in ("True", "False"), "Unknown layout reuse")
        if has_baseline:
            require(plan.get("baseline_reused") in ("True", "False"), "Missing or invalid baseline reuse")
        if plan["layout_reused"] == "True":
            continue
        requests = int(plan["owner_requests"])
        require(requests >= 0, "Negative owner request count")
        rebuilds.append((row.ms, requests, plan.get("baseline_reused") == "True"))
    return dict(count=len(rebuilds), slow=sum(ms >= 100 for ms, _, _ in rebuilds),
                small=sum(n <= 3 for _, n, _ in rebuilds),
                shared=sum(shared for _, _, shared in rebuilds) if has_baseline else None,
                median=round(statistics.median(ms for ms, _, _ in rebuilds), 2) if rebuilds else None)


def report_materials(groups):
    for reason, group in sorted(groups.items()):
        print(f"Static material={reason}  steps={len(group)}  water requests={sum(n for _, n in group)}  "
              f"updates >=100ms={sum(row.ms >= 100 for row, _ in group)}  "
              f"GC intervals={sum(bool(row.collections) for row, _ in group)}  "
              f"median update={statistics.median(row.ms for row, _ in group):.2f}")


def report_planning(groups):
    for (reason, collected), values in sorted(groups.items()):
        updates, costs, planning, membership = zip(*values)
        combined = ""
        if any(ms is not None for ms in membership):
            require(None not in membership, "Incomplete membership timings")
            combined = f"  median membership + planning={statistics.median(v.combined_ms for v in values):.2f}"
        print(f"Layout change={reason}  GC interval={collected}  steps={len(values)}  "
              f"updates >=100ms={sum(ms >= 100 for ms in updates)}  "
              f"updates >=200ms={sum(ms >= 200 for ms in updates)}  median update={statistics.median(updates):.2f}  "
              f"dispatches >=200ms={sum(ms >= 200 for ms in costs)}  median dispatch={statistics.median(costs):.2f}  "
              f"median planning={statistics.median(planning):.2f}{combined}")


def native_groups(rows, plans):
    """Split the live read from verification, excluding ambiguous or interrupted samples."""
    require(sum(r.steps for r in rows) == len(plans), "Incomplete native trace")
    check_body_counts(plans)
    groups = defaultdict(list)
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture or row.collections:
            continue
        plan = plans[index - 1]
        kind = projection_kind(plan)
        columns = int(plan["native_terrain_columns_read"])
        require(columns >= 0, "Invalid terrain column count")
        capture = float(plan["capture_ms"])
        parts = {key: float(plan[f"native_{key}_ms"])
                 for key in ("environment", "bodies", "environment_verify", "bodies_verify")}
        require(all(math.isfinite(ms) and ms >= 0 for ms in (capture, *parts.values())),
                "Invalid native read duration")
        # Capture also includes lifecycle observation. Verification runs later.
        remainder = capture - parts["environment"] - parts["bodies"]
        require(remainder >= -0.002, "Native read exceeds capture duration")
        groups[kind, columns > 0].append(dict(capture=capture, **parts, remainder=max(0, remainder)))
    return groups


def report_native(groups):
    for (kind, terrain), group in sorted(groups.items()):
        print(f"Live read  projection={kind}  terrain columns read={terrain}  n={len(group)}  median ms",
              {k: round(statistics.median(s[k] for s in group), 2) for k in group[0]})


def stage_intervals(rows, plans, samples, *, include_collections=False):
    """Pair isolated steps. By default exclude intervals with a recorded collection."""
    require(sum(r.steps for r in rows) == len(samples) == len(plans), "Incomplete stage timings")
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture or (row.collections and not include_collections):
            continue
        sample = samples[index - 1]
        reuse = plans[index - 1]["layout_reused"]
        require(reuse in ("True", "False"), "Unknown layout reuse")
        rebuilt = reuse == "False"
        keys = ["simulation", "history", "bindings", "association", "capture", "membership"]
        if rebuilt:
            keys.extend(["project", "damage", "registry", "consumer"])
            if any(key in sample for key in ("reconcile_us", "index_wait_us", "index_check_us")):
                keys.extend(["index", "reconcile", "index_wait", "index_check"])
            else:
                # Earlier traces combine reconciliation and the worker join,
                # or include them both in the final plan check.
                if "index_us" in sample:
                    keys.append("index")
                if "handoff_us" in sample:
                    keys.append("handoff")
        keys.extend(["plan", "reread", "verify", "dispatch", "closure"])
        # Earlier traces include field readback and owner checks in closure.
        if "settle_us" in sample:
            keys.extend(["settle", "owners"])
        values = {key[:-3]: int(value) for key, value in sample.items() if key.endswith("_us")}
        require(set(keys) == values.keys() and min(values.values()) >= 0 and
                sum(values.values()) <= row.dispatch_ms * 1000 + 1, "Inconsistent stage timings")
        yield row, plans[index - 1], rebuilt, values


def stages(rows, plans, samples):
    groups = defaultdict(list)
    for _, _, rebuilt, values in stage_intervals(rows, plans, samples):
        groups[rebuilt].append(values)
    return groups


def unmeasured_ms(row, measured_us):
    # Timestamps are rounded per dispatch and truncated per stage.
    return {
        "other_dispatch": max(0, row.dispatch_ms - measured_us / 1000),
        "outside_dispatch": max(0, row.ms - row.dispatch_ms),
    }


def slow_stages(rows, plans, samples, minimum_ms=200):
    """Count the largest time slice of each slow single-step update, without assigning cause."""
    groups = defaultdict(Counter)
    for row, _, _, values in stage_intervals(rows, plans, samples, include_collections=True):
        if row.ms < minimum_ms:
            continue
        costs = {k: v / 1000 for k, v in values.items()}
        costs.update(unmeasured_ms(row, sum(values.values())))
        largest = max(costs.values())
        names = [key for key, ms in costs.items() if ms == largest]
        groups[bool(row.collections)][names[0] if len(names) == 1 else "tied"] += 1
    return groups


def flame_ticks(log):
    """An incident sample may be absent when multiple fire steps share an update."""
    seen = set()
    flames = set()
    for line in log.splitlines():
        if not line.startswith("INCIDENT "):
            continue
        fields = dict(item.split("=", 1) for item in line.split()[1:])
        tick, count = int(fields["tick"]), int(fields["flames"])
        require(tick not in seen and count >= 0, "Invalid incident sample")
        seen.add(tick)
        if count:
            flames.add(tick)
    return flames


def update_breakdown(rows, plans, samples, flames=()):
    """Additive means within each group. Flame samples also belong to a layout group."""
    groups = defaultdict(list)
    split = any("native_bodies_ms" in plan for plan in plans)
    for row, plan, rebuilt, values in stage_intervals(rows, plans, samples):
        measured = sum(values.values())
        read = values["capture"] + values["reread"]
        delivery = values["dispatch"] + values["closure"] + values.get("settle", 0) + values.get("owners", 0)
        costs = {"read": read / 1000}
        if split:
            bodies = float(plan.get("native_bodies_ms", "nan"))
            # Stage durations truncate to microseconds. Nested timers round to the nearest.
            capture = values["capture"] / 1000
            require(0 <= bodies <= capture + .002, "Missing or inconsistent native body time")
            bodies = min(bodies, capture)
            costs = {"objects": bodies, "other_reads": read / 1000 - bodies}
        costs.update(prepare=(measured - read - delivery) / 1000,
                     step_and_closure=delivery / 1000, **unmeasured_ms(row, measured))
        groups["rebuilt" if rebuilt else "reused"].append(costs)
        if flames and int(plan["tick"]) in flames:
            groups["flames"].append(costs)
    return {key: (len(group), {k: statistics.mean(s[k] for s in group) for k in group[0]})
            for key, group in groups.items()}


def flame_readbacks(log, rows, plans, samples, flames):
    """Wall time inside dispatch. Returning the counter can wait on earlier GPU work."""
    ticks = {int(plan["tick"]): values["dispatch"] / 1000
             for _, plan, _, values in stage_intervals(rows, plans, samples)
             if int(plan["tick"]) in flames}
    if not ticks:
        return []
    issue, read = {}, {}
    names = {"wildfire_timberborn_gpu_dispatch_kernel_completed": issue,
             "wildfire_timberborn_gpu_readback_completed": read}
    for line in log.splitlines():
        target = names.get(line.partition(" ")[0])
        if target is None:
            continue
        fields = dict(item.split("=", 1) for item in line.split()[1:])
        tick = int(fields["tick"])
        if tick not in ticks or (target is issue and fields["kernel"] not in ("SimulateFullGrid", "SimulateChangedFields")):
            continue
        value = float(fields["elapsed_ms"])
        require(tick not in target and math.isfinite(value) and value >= 0, "Invalid GPU timing")
        target[tick] = value
    if not read and not issue:
        return []  # Older builds may lack both timers.
    require(read.keys() == issue.keys() == ticks.keys(), "Incomplete flame timings")
    require(all(issue[t] + read[t] <= ticks[t] + .002 for t in ticks), "GPU time exceeds dispatch")
    return [(issue[t], read[t]) for t in ticks]


def heap_groups(rows, plans, samples):
    """Net process heap changes during isolated steps, by material and native reuse."""
    require(sum(row.steps for row in rows) == len(samples) == len(plans), "Incomplete heap trace")
    groups = defaultdict(list)
    index = 0
    for row in rows:
        index += row.steps
        if row.steps != 1 or row.capture or row.collections:
            continue
        sample = samples[index - 1]
        deltas = {key[:-5]: int(value) for key, value in sample.items() if key.endswith("_heap")}
        keys = {key[:-3] for key in sample if key.endswith("_us")}
        require(deltas and deltas.keys() == keys, "Incomplete stage heap data")
        plan = plans[index - 1]
        flags = plan["layout_reused"], plan["native_projection_reused"]
        require(all(flag in ("True", "False") for flag in flags), "Unknown reuse status")
        groups[flags].append(deltas)
    return groups


def report_heap(groups):
    for (layout, native), samples in sorted(groups.items()):
        totals = [sum(sample.values()) for sample in samples]
        print(f"Net heap KiB  same layout={layout}  same native projection={native}  n={len(samples)}  "
              f"median={statistics.median(totals)/1024:.1f}",
              {key: round(statistics.median(sample[key] for sample in samples)/1024, 1) for key in samples[0]})


def report_stages(groups):
    for rebuilt, samples in sorted(groups.items()):
        print(f"Rebuilt={rebuilt}  steps={len(samples)}  median ms",
              {key: round(statistics.median(sample[key] for sample in samples) / 1000, 2)
               for key in samples[0]})


def report(rows):
    def describe(label, group):
        if not group:
            return
        ms = sorted(row.ms for row in group)
        print(f"{label}  n={len(ms)}  steps={sum(r.steps for r in group)}  "
              f"median={statistics.median(ms):.2f}  p95={ms[math.ceil(.95 * len(ms)) - 1]:.2f}  "
              f"max={max(ms):.2f}  >=100ms={sum(t >= 100 for t in ms)}  "
              f"median dispatch={statistics.median(r.dispatch_ms for r in group):.2f}  "
              f"GC intervals={sum(bool(r.collections) for r in group)}")

    ordinary = [r for r in rows if not r.capture]
    describe("All intervals", rows)
    describe("Save or screenshot requested", [r for r in rows if r.capture])
    describe("No step", [r for r in ordinary if not r.steps])
    describe("With steps", [r for r in ordinary if r.steps])
    describe("One step", [r for r in ordinary if r.steps == 1])
    describe("One step without recorded GC", [r for r in ordinary if r.steps == 1 and not r.collections])
    describe("Multiple steps", [r for r in ordinary if r.steps > 1])
    print(f"Histogram at {THRESHOLDS_MS} ms, quiet then with steps  {histogram(rows)}")
    print("Total ms past each threshold during updates with fire work ",
          {ms: round(excess_ms(rows, ms), 2) for ms in THRESHOLDS_MS})
    total, long, collected = long_updates(rows)
    print(f"Fire updates >=200ms  {long}/{total}  with GC={collected}  without GC={long-collected}")
    gaps = spacing(rows)
    if gaps:
        print(f"Spacing between updates with steps in ms  n={len(gaps)}  median={statistics.median(gaps):.2f}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    parser.add_argument("opening_tick", type=int)
    parser.add_argument("closing_tick", type=int)
    args = parser.parse_args()
    log = (args.trial / "game.log").read_text()
    quiet = args.trial / "dispatch.tsv"
    rows = intervals((args.trial / "frames.tsv").read_text(), log, args.opening_tick, args.closing_tick,
                     quiet=quiet.read_text() if quiet.exists() else None)
    report(rows)
    if quiet.exists():
        print("Buffered dispatch timing only. No per-stage breakdown.")
        raise SystemExit(0)
    if "wildfire_timberborn_followup_profile " in log:
        steps = tick_samples(log, "wildfire_timberborn_step_profile", args.opening_tick, args.closing_tick)
        followups = tick_samples(log, "wildfire_timberborn_followup_profile", args.opening_tick, args.closing_tick)
        report_steps(step_times(rows, steps, followups))
    plans = tick_samples(log, "wildfire_owned_runtime_profile", args.opening_tick, args.closing_tick)
    report_planning(plan_groups(rows, plans))
    if any("native_terrain_columns_read" in plan for plan in plans):
        report_native(native_groups(rows, plans))
    if any("water_enter" in plan for plan in plans):
        report_materials(material_groups(rows, plans))
        print("Single-step rebuilds (small means at most three owned cells)", rebuild_summary(rows, plans))
    if "wildfire_stage_cost " in log:
        samples = tick_samples(log, "wildfire_stage_cost", args.opening_tick, args.closing_tick)
        report_stages(stages(rows, plans, samples))
        for collected, counts in sorted(slow_stages(rows, plans, samples).items()):
            print(f"Largest slice on single steps >=200ms  GC interval={collected}  "
                  f"n={sum(counts.values())}", dict(counts.most_common()))
        flames = flame_ticks(log)
        for group, (count, means) in sorted(update_breakdown(rows, plans, samples, flames).items()):
            print(f"Update mean ms  group={group}  n={count}  total={sum(means.values()):.2f}",
                  {key: round(value, 2) for key, value in means.items()})
        if flames and (times := flame_readbacks(log, rows, plans, samples, flames)):
            issue, read = zip(*times)
            print(f"Within flame dispatch  n={len(times)}  mean submission ms={statistics.mean(issue):.3f}  "
                  f"mean readback including waits ms={statistics.mean(read):.3f}")
        if any(key.endswith("_heap") for sample in samples for key in sample):
            report_heap(heap_groups(rows, plans, samples))
