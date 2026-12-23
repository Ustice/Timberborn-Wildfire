"""Match every displayed update and settled tick of two disposable settlement replays."""
import argparse
import hashlib
import json
import math
import re
import statistics
import subprocess
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

from population import paired_population

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from body_counts import check_body_counts
from player_receipt import active_mods, check_package

SOURCE = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b"
DAWN, SHIFT, END = 417, 512, 1185


def require(condition, message):
    if not condition:
        raise ValueError(message)


@dataclass(frozen=True)
class FireClock:
    # Count steps relative to the start of this recording. Saved step numbers
    # only enter when matching the log. One phase unit is 0.2 game seconds.
    saved_step: int = 0
    phase: int = 0

    def steps(self, tick, period=5):
        return (tick * 3 + self.phase) // period

    def due_tick(self, step, period=5):
        return (step * period - self.phase + 2) // 3


@dataclass(frozen=True)
class Interval:
    ms: float
    first: int
    last: int
    collections: int
    period: int = 5  # native ticks per three fire steps
    fire: FireClock = FireClock()

    @property
    def ticks(self):
        return self.last - self.first

    @property
    def step(self):
        return self.fire.steps(self.last, self.period)

    @property
    def opportunities(self):
        return self.step - self.fire.steps(self.first, self.period)


def intervals(trace, end=END, period=5, *, local=False, fire=FireClock()):
    require(period in (5, 6), "Unknown fire cadence")
    header, *lines = trace.splitlines()
    label, rate = header.split("\t")
    frequency = int(rate)
    require(label == "frequency" and frequency > 0 and len(lines) > 1, "Empty or invalid trace")
    frames = [tuple(map(int, line.split("\t"))) for line in lines]
    require(frames[0][2:4] == (0, 0) and frames[-2][2] < end <= frames[-1][2], "Misaligned endpoints")
    result = []
    for frame, stamp, tick, clock, work, gc in frames:
        require(work in (0, 1) and abs(clock - tick) <= 1, "Clock and settled tick disagree")
        if not local:
            require(work == int((clock + 351) % 768 < SHIFT), "Unexpected native work schedule")
    for previous, current in zip(frames, frames[1:]):
        count, stamp, tick, clock, _, gc = current
        require(count == previous[0] + 1 and stamp > previous[1] and tick >= previous[2]
                and clock >= previous[3] and gc >= previous[5], "Frame or tick discontinuity")
        result.append(Interval((stamp - previous[1]) * 1000 / frequency, previous[2], tick, gc - previous[5], period, fire))
    return result


def summarize(rows):
    require(rows, "Missing interval group")
    values = sorted(r.ms for r in rows)
    n = len(values)
    def percentile(p):
        return round(values[math.ceil(p * n) - 1], 2)
    return dict(n=n, ticks=sum(r.ticks for r in rows), seconds=round(sum(values)/1000, 3),
                median=round(statistics.median(values), 2), mean=round(statistics.mean(values), 2),
                p95=percentile(.95), p99=percentile(.99), peak=round(values[-1], 2),
                over50=sum(ms >= 50 for ms in values), over100=sum(ms >= 100 for ms in values),
                over200=sum(ms >= 200 for ms in values), gc=sum(r.collections for r in rows),
                slowGc=sum(r.ms >= 100 and r.collections > 0 for r in rows),
                over200Gc=sum(r.ms >= 200 and r.collections > 0 for r in rows),
                excess100=round(sum(max(0, ms - 100) for ms in values), 1),
                excess=round(sum(max(0, ms - 50) for ms in values), 1))


def full_window(rows):
    # Only a complete recording or speed segment includes every intervening frame.
    result = summarize(rows)
    result["nativeTicksPerSecond"] = round(1000 * result["ticks"] / math.fsum(r.ms for r in rows), 3)
    return result


def groups(rows):
    out = defaultdict(list)
    for row in rows:
        out["all"].append(row)
        if row.ticks:
            out["ticks"].append(row)
        kind = "idle" if not row.ticks else "multiple" if row.ticks > 1 else "due" if row.opportunities else "between"
        out[kind].append(row)
        if row.opportunities:
            out["scheduled"].append(row)
        if row.last < DAWN:
            period = "opening"
        elif row.last < DAWN + 64:
            period = "morning"
        elif row.last < DAWN + SHIFT:
            period = "day"
        elif row.last < END:
            period = "night"
        else:
            period = "end"
        out[period].append(row)
        if row.opportunities:
            out[period + "Scheduled"].append(row)
    return {key: full_window(group) if key == "all" else summarize(group) for key, group in out.items()}


def day_profile(rows):
    # Use the tick visible at the end of each frame. Keep the last partial
    # day of the opening save and the next dawn out of the 24-hour chart.
    hours = [[] for _ in range(24)]
    for row in rows:
        if DAWN <= row.last < END:
            hours[(row.last - DAWN) // 32].append(row)
    return [summarize(group) for group in hours]


def verify_control(probe):
    expected = {"manifest.json", "Scripts/FrameRecorder.dll"}
    files = set()
    for path in probe.rglob("*"):
        require(not path.is_symlink(), "No links allowed in the control")
        if path.is_dir():
            continue
        require(path.is_file(), "Unexpected control entry")
        files.add(path.relative_to(probe).as_posix())
    require(files == expected, "Control must contain only the recorder")


def audit(folder, mode, end=END, period=5, *, local_source=None, sweep=False, budget=False, fire=FireClock()):
    if fire != FireClock():
        require(mode == "wildfire" and local_source and not sweep and not budget and period == 5 and
                (folder / "local-trace").exists(), "Saved clocks require an individual diagnostic replay")
    require((folder / "tick-budget").exists() == (folder / "budget.tsv").exists() == budget,
            "Synthetic delays cannot be mixed with ordinary frame recordings")
    require(not (folder / "local-verify").exists(), "Projection audit cannot provide frame timings")
    require(not (folder / "audit-fields").exists(), "Field audit cannot provide frame timings")
    verify = Path(__file__).resolve().parents[1] / "season/verify-archive.ts"
    subprocess.run(["bun", str(verify), str(folder)], check=True)
    require((folder / "baseline").read_text() == mode, "Wrong comparison side")
    source = folder / "copy" / (folder.name + ".timber")
    require((folder / "local-source").exists() == (local_source is not None), "Mismatched trial type")
    require(hashlib.sha256(source.read_bytes()).hexdigest() == (local_source or SOURCE), "Input changed")
    probe = folder / "probe"
    assemblies = {p.name for p in (probe / "Scripts").iterdir()}
    if mode == "control":
        verify_control(probe)
    else:
        require(assemblies == {"FrameRecorder.dll", "Wildfire.Core.dll", "Wildfire.Timberborn.dll"},
                "Unexpected Wildfire build")
    log = (folder / "game.log").read_text()
    # The original field audits predate the marker. Even if no local plan
    # qualified, each publication forced an independent GPU readback.
    require(not re.search(r"^wildfire_field_updates_verified ", log, re.M),
            "Field audit cannot provide frame timings")
    mods = active_mods(log)
    title = "Frame Recorder" if mode == "control" else "Wildfire"
    require(len(mods) == 1 and mods[0].startswith(f"- {title} (v"),
            "Another mod is active or expected mod missing")
    before, marker, _ = log.partition("BASELINE complete ")
    require(marker and not re.search(r"Exception:|BASELINE failed|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Native trial failed")
    display = re.findall(r"^BASELINE start (.+)$", before, re.M)
    require(len(display) == 1, "Missing display settings")
    rows = intervals((folder / "native.tsv").read_text(), end, period, local=local_source is not None, fire=fire)
    require(f"BASELINE complete ticks={rows[-1].last} frames={len(rows)+1}" in log, "Incomplete capture")
    if mode == "control":
        require(not re.search("^wildfire_", log, re.M), "Wildfire ran during control")
    elif sweep:
        check_package(folder, "FrameRecorder")
        verify_player_run(before, log, rows[-1].step)
    else:
        steps = [(int(a), int(b)) for a, b in re.findall(
            r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", before, re.M)]
        require((folder / "paired-ticks").exists() == (period == 6), "Unmatched trial cadence")
        cadence = re.findall(r"^wildfire_timberborn_cadence_configured interval_ms=(\d+)$", before, re.M)
        require(cadence == [str(200 * period)], "Unexpected dispatcher interval")
        require(steps == [(fire.due_tick(i, period), fire.saved_step + i) for i in range(1, rows[-1].step + 1)],
                "Missing or misaligned Wildfire step")
        verify_dispatches(rows, before)
    version = re.findall(r"^Starting game version (.+)$", before, re.M)
    require(len(version) == 1, "Missing game build")
    return (display[0], version[0]), rows


def paired_ticks(a, b):
    """Use only tick numbers with exactly one tick in both enclosing intervals."""
    def index(rows):
        return {row.last: row for row in rows if row.ticks == 1}
    left, right = index(a), index(b)
    require(a[0].period == b[0].period, "Mismatched fire schedules")
    matched = sorted(left.keys() & right.keys())
    result = {}
    for due, name in [(True, "due"), (False, "between")]:
        keys = [t for t in matched if bool(left[t].opportunities) == due]
        require(keys, "No matched " + name + " ticks")
        pairs = [(left[t], right[t]) for t in keys]
        result[name] = dict(
            control=summarize([x for x, _ in pairs]), wildfire=summarize([y for _, y in pairs]),
            medianDifference=round(statistics.median(y.ms-x.ms for x, y in pairs), 2),
            longer=sum(y.ms > x.ms for x, y in pairs))
    return result


def verify_dispatches(rows, log):
    """The dispatch timer must fit inside the interval the native clock assigned it."""
    times = [(int(t), float(ms)) for t, ms in re.findall(
        r"^wildfire_timberborn_dispatch_completed tick=(\d+) .*?elapsed_ms=([0-9.]+)", log, re.M)]
    first = rows[-1].fire.saved_step + 1
    require([t for t, _ in times] == list(range(first, first + rows[-1].step)), "Missing dispatch timings")
    for row in rows:
        window = times[row.step - row.opportunities:row.step]
        require(sum(ms for _, ms in window) <= row.ms + .0005 * len(window),
                f"Dispatch outside native frame at {row.last}")


def layout_costs(group):
    """One dispatch per interval. Preserve collections in the wall and stage samples."""
    def duration(value):
        ms = float(value)
        require(math.isfinite(ms) and ms >= 0, "Invalid stage time")
        return ms

    result = {}
    stages_by_name = dict(capture=("capture_ms", "reread_ms"), plan=("membership_ms", "plan_ms"))
    # Old traces lack the inner capture timers. Never compare a partial sample
    # with a full one, or add either nested timer to the total capture time.
    inner = ("native_bodies_ms", "native_environment_ms")
    if any(key in p for _, p in group for key in inner):
        for _, p in group:
            require(all(k in p for k in inner), "Missing inner capture timer")
            require(sum(duration(p[k]) for k in inner) <= duration(p["capture_ms"]) + .002,
                    "Inner capture timers exceed capture time")
        stages_by_name.update(bodies=(inner[0],), environment=(inner[1],))
    worker = "native_field_worker_ms"
    if any(worker in p for _, p in group):
        for _, p in group:
            require(worker in p and duration(p[worker]) <= duration(p["capture_ms"]) + .001,
                    "Missing field worker time or worker outside capture")
            if "bodies" in stages_by_name:
                require(duration(p[worker]) <= sum(duration(p[k]) for k in inner) + .002,
                        "Field worker outside native read")
        stages_by_name["fieldWorker"] = (worker,)
    for kind, flag in (("rebuild", "False"), ("reuse", "True")):
        selected = [(r, plan) for r, plan in group if plan["layout_reused"] == flag]
        if not selected:
            continue
        stages = {}
        for name, keys in stages_by_name.items():
            values = [sum(duration(plan[key]) for key in keys) for _, plan in selected]
            stages[name] = round(statistics.median(values), 2)
        if "fieldWorker" in stages and "environment" in stages:
            # The reader starts and joins inside the native walk. Even if all
            # non-body time ran alongside the worker, the rest had to overlap
            # body checks. Subtract within each step, including serial zeros.
            overlap = [max(0, duration(p[worker]) - duration(p["native_environment_ms"])) for _, p in selected]
            stages["fieldOverlapMin"] = round(statistics.median(overlap), 2)
        result[kind] = dict(intervals=summarize([r for r, _ in selected]), medianMs=stages)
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
            stats["fallbackSteps"] += int(hits > 0)
            for key, n in (("created", created), ("deleted", deleted), ("added", added), ("removed", removed),
                           ("missedAdds", missed_a), ("missedRemovals", missed_r), ("fallbackHits", hits)):
                stats[key] += n
        before = count
    require(before is not None, "No membership readings")
    if grouped:
        stats["families"] = dict(families)
    return dict(stats, closing=before, withoutLifetimeEvents=quiet_refreshes(plans))


def stage_report(rows, plans, samples):
    """Timing includes all steps. Heap estimates need a single step and no collection in the full interval."""
    clean = {r.step for r in rows if r.opportunities == 1 and r.collections == 0}
    times, heap = {}, {}
    for reused, label in [("True", "reuse"), ("False", "rebuild")]:
        group = [sample for plan, sample in zip(plans, samples) if plan["layout_reused"] == reused]
        if not group:
            continue
        keys = sorted(k[:-3] for k in group[0] if k.endswith("_us"))
        require(keys and all(sorted(k[:-3] for k in row if k.endswith("_us")) == keys for row in group) and
                all(int(row[k + "_us"]) >= 0 for row in group for k in keys), "Incomplete stage timing")
        times[label] = {k: statistics.median(int(row[k + "_us"]) for row in group) / 1000 for k in keys}
        require(all(sorted(k[:-5] for k in row if k.endswith("_heap")) == keys for row in group),
                "Incomplete stage heap samples")
        net = [{k: int(row[k + "_heap"]) / 1024 for k in keys} for row in group if int(row["tick"]) in clean]
        if net:
            heap[label] = dict(n=len(net), total=statistics.median(sum(r.values()) for r in net),
                               stages={k: statistics.median(r[k] for r in net) for k in keys})
    return dict(stageMedianMs=times, medianNetHeapKiB=heap)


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
    """Join accepted plans only when a single step can explain the interval."""
    end = rows[-1].step
    def events(name):
        samples = [dict(item.split("=", 1) for item in line.split()[1:])
                   for line in log.splitlines() if line.startswith(name + " ")]
        samples = [s for s in samples if int(s["tick"]) <= end]
        require([int(s["tick"]) for s in samples] == list(range(1, end + 1)), "Missing " + name)
        return samples

    plans = events("wildfire_owned_runtime_profile")
    changes = events("wildfire_timberborn_delta_consumer_completed")
    result = dict(ignitions=sum(int(s["started_burning"]) for s in changes), costs={})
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


def local_schedule(folder):
    starts = re.findall(r"^BASELINE local origin=(\d+) speed=1$", (folder / "game.log").read_text(), re.M)
    require(len(starts) == 1, "Missing local opening clock")
    schedule = {}
    for row in (folder / "native.tsv").read_text().splitlines()[1:]:
        _, _, tick, _, work, _ = map(int, row.split())
        require(schedule.setdefault(tick, work) == work, "Work status changed between ticks")
    return int(starts[0]), schedule


def verify_player_run(before, log, steps):
    require("wildfire_timberborn_runtime_initialize_completed status=ready " in before and
            "compatibility_probe_status=compatible degraded_features=none" in before,
            "Missing packaged Wildfire runtime")
    finished = re.findall(r"^wildfire_timberborn_gpu_simulator_disposed tick=(\d+) ", log, re.M)
    require(finished == [str(steps)], "Unexpected final GPU tick")
    require(not re.search(r"^wildfire_.*(?:fire_started=[1-9]|started_burning=[1-9])", before, re.M),
            "Unexpected fire during the pre-ignition sample")


def long_frames(rows):
    # Count a frame spanning several steps once. Keep the exact elapsed
    # time here, since summarize rounds seconds for display.
    elapsed = sum(row.ms for row in rows)
    slow = [row for row in rows if row.ms >= 50]
    return dict(perSecond=round(1000 * len(slow) / elapsed, 2),
                elapsedPercent=round(100 * sum(row.ms for row in slow) / elapsed, 2),
                scheduled=sum(row.opportunities > 0 for row in slow),
                withCollection=sum(row.collections > 0 for row in slow))


def scheduled_frames(rows):
    # A single missed refresh on a 60 Hz display can fall below the
    # 50 ms threshold. Count those intervals against the entire run.
    due = [row for row in rows if row.opportunities]
    slow = sum(row.ms >= 25 for row in due)
    return dict(n=len(due), over25=slow, over25PerSecond=round(1000 * slow / sum(row.ms for row in rows), 2))


def speed_groups(rows):
    # Speed changes after the frame containing each boundary tick.
    groups = [[], [], []]
    for row in rows:
        groups[row.first // 96].append(row)
    for speed, group in enumerate(groups, 1):
        require(group and group[-1].last == speed * 96, "Speed transition crossed multiple ticks")
    return [dict(speed=speed, over25=sum(r.ms >= 25 for r in group), longFrames=long_frames(group),
                 scheduledFrames=scheduled_frames(group), **full_window(group))
            for speed, group in enumerate(groups, 1)]


def check_steam_pair(control, wildfire):
    # Earlier recordings only have the game version in the log. Never mix
    # those with pinned trials or compare across a silent Steam update.
    paths = [folder / "steam-build.json" for folder in (control, wildfire)]
    if not any(path.exists() for path in paths):
        return
    require(all(path.is_file() for path in paths), "Missing paired Steam receipt")
    a, b = (json.loads(path.read_text()) for path in paths)
    fields = {"branch", "build", "manifest", "managedSha256", "managedCount", "version"}
    require(isinstance(a, dict) and isinstance(b, dict) and a.keys() == fields | {"recorder"}
            and b.keys() == fields | {"mod", "probes"}, "Wrong Steam recording roles")
    require(all(a[key] and a[key] == b[key] for key in fields),
            "Different Steam builds or game assemblies")


def compare_local(control, wildfire):
    check_steam_pair(control, wildfire)
    seal = (control / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", seal) and (wildfire / "local-source").read_text() == seal,
            "Different local sources")
    sweep = (control / "speed-sweep").exists()
    require(sweep == (wildfire / "speed-sweep").exists(), "Mixed speed protocols")
    phases = (control / "tick-phases").exists()
    require(phases == (wildfire / "tick-phases").exists() == (control / "phases.tsv").exists()
            == (wildfire / "phases.tsv").exists() and (sweep or not phases), "Mixed or incomplete phase recordings")
    end = 288 if sweep else 240
    settings, a = audit(control, "control", end, local_source=seal, sweep=sweep)
    other, b = audit(wildfire, "wildfire", end, local_source=seal, sweep=sweep)
    require(settings == other and a[-1].last == b[-1].last == end, "Unmatched clock, build or display")
    start, work = local_schedule(control)
    other_start, other_work = local_schedule(wildfire)
    require(start == other_start and all(work[t] == other_work[t] for t in work.keys() & other_work.keys()),
            "Different local clock or work schedule")

    if sweep:
        return dict(display=settings[0], version=settings[1], population=paired_population(control, wildfire),
                    control=speed_groups(a), wildfire=speed_groups(b),
                    paired=paired_ticks(a, b))

    def overview(rows):
        return dict(all=full_window(rows), ticks=summarize([r for r in rows if r.ticks]))

    fuel = rebuild_counts(b, (wildfire / "game.log").read_text())
    if (wildfire / "local-trace").exists():
        require("stageMedianMs" in fuel and "families" in fuel.get("membership", {}),
                "Local trace missing stage or membership evidence")
    # The day 452 morning bins have no meaning on another settlement.
    fuel.pop("morning")
    fuel["costs"].pop("morning")
    return dict(display=settings[0], version=settings[1], control=overview(a), wildfire=overview(b),
                paired=paired_ticks(a, b), fuel=fuel)


def compare(control, wildfire):
    if (control / "local-source").exists() or (wildfire / "local-source").exists():
        return compare_local(control, wildfire)
    check_steam_pair(control, wildfire)
    period = 6 if (wildfire / "paired-ticks").exists() else 5
    settings, a = audit(control, "control", period=period)
    other, b = audit(wildfire, "wildfire", period=period)
    require(settings == other and a[-1].last == b[-1].last == END, "Unmatched clock, build or display")
    fuel = rebuild_counts(b, (wildfire / "game.log").read_text())
    require(("membership" in fuel) == (wildfire / "watch-members").exists(), "Wrong membership build")
    return dict(display=settings[0], version=settings[1], period=period, control=groups(a), wildfire=groups(b),
                fuel=fuel,
                hours=[day_profile(a), day_profile(b)], paired=paired_ticks(a, b))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("wildfire", type=Path)
    args = parser.parse_args()
    print(json.dumps(compare(args.control, args.wildfire), indent=2))
