"""Match every displayed update and settled tick of two disposable settlement replays."""
import argparse
import json
import re
import statistics
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

from dispatch import verify_dispatches
from frame_clock import DAWN, SHIFT, END, FireClock, Interval, collection_gaps, full_window, intervals, summarize
from material_report import fuel_report, rebuild_counts as rebuild_counts
from population import paired_population
from recording import check_steam_pair, graphics_settings, recording_log, recording_settings, require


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


@dataclass(frozen=True)
class AuditedTrial:
    settings: tuple[str, str]
    rows: list[Interval]
    log: str
    dispatch_ms: list[float]
    graphics: dict[str, str] | None

    @property
    def conditions(self):
        display, version = self.settings
        return dict(display=display, version=version, graphics=self.graphics)

    def fuel(self):
        return fuel_report(self.rows, self.log, self.dispatch_ms)


def audit(folder, mode, end=END, period=5, **options):
    trial = audit_trial(folder, mode, end, period, **options)
    return trial.settings, trial.rows


def audit_trial(folder, mode, end=END, period=5, *, local_source=None, sweep=False, budget=False, fire=None):
    restored = fire is not None
    if restored:
        require(mode == "wildfire" and local_source and not budget and period == 5 and
                (sweep or (folder / "local-trace").exists()), "Saved clocks require an individual Wildfire replay")
    else:
        fire = FireClock()
    log = recording_log(folder, mode, local_source, sweep=sweep, budget=budget)
    rows = intervals((folder / "native.tsv").read_text(), end, period, local=local_source is not None, fire=fire)
    settings, before = recording_settings(log, rows[-1].last, len(rows) + 1)
    durations = []
    if mode == "control":
        require(not re.search("^wildfire_", log, re.M), "Wildfire ran during control")
    elif sweep:
        seeded = re.findall(r"^wildfire_timberborn_gpu_indirect_renderer_seeded tick=(\d+) ", before, re.M)
        require(seeded == ([str(fire.saved_step)] if restored else []), "Unexpected restored GPU tick")
        verify_player_run(before, log, fire.saved_step + rows[-1].step)
    else:
        steps = [(int(a), int(b)) for a, b in re.findall(
            r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", before, re.M)]
        require((folder / "paired-ticks").exists() == (period == 6), "Unmatched trial cadence")
        cadence = re.findall(r"^wildfire_timberborn_cadence_configured interval_ms=(\d+)$", before, re.M)
        require(cadence == [str(200 * period)], "Unexpected dispatcher interval")
        require(steps == [(fire.due_tick(i, period), fire.saved_step + i) for i in range(1, rows[-1].step + 1)],
                "Missing or misaligned Wildfire step")
        if local_source:
            require(before.count("BASELINE local origin=") == 1, "Missing or duplicate local clock")
        durations = verify_dispatches(rows, before)
    return AuditedTrial(settings, rows, before, durations, graphics_settings(before))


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


def paired_conditions(control, wildfire, end):
    require(control.settings == wildfire.settings, "Unmatched game build or display")
    require(control.graphics == wildfire.graphics,
            f"Different graphics settings {control.graphics} vs {wildfire.graphics}")
    require(control.rows[-1].last == wildfire.rows[-1].last == end, "Unmatched clock")
    return control.conditions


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
    presentation = (control / "presentation").exists()
    require(presentation == (wildfire / "presentation").exists() == (control / "presentation.tsv").exists()
            == (wildfire / "presentation.tsv").exists() and (phases or not presentation),
            "Mixed or incomplete presentation recordings")
    end = 288 if sweep else 240
    reference = audit_trial(control, "control", end, local_source=seal, sweep=sweep)
    trial = audit_trial(wildfire, "wildfire", end, local_source=seal, sweep=sweep)
    conditions = paired_conditions(reference, trial, end)
    a, b = reference.rows, trial.rows
    start, work = local_schedule(control)
    other_start, other_work = local_schedule(wildfire)
    require(start == other_start and all(work[t] == other_work[t] for t in work.keys() & other_work.keys()),
            "Different local clock or work schedule")

    if sweep:
        return dict(**conditions, population=paired_population(control, wildfire),
                    control=speed_groups(a), wildfire=speed_groups(b),
                    collectionGaps=dict(control=collection_gaps(a), wildfire=collection_gaps(b)),
                    paired=paired_ticks(a, b))

    def overview(rows):
        return dict(all=full_window(rows), ticks=summarize([r for r in rows if r.ticks]))

    fuel = trial.fuel()
    if (wildfire / "local-trace").exists():
        require("stageMedianMs" in fuel and "families" in fuel.get("membership", {}),
                "Local trace missing stage or membership evidence")
    # The day 452 morning bins have no meaning on another settlement.
    fuel.pop("morning")
    fuel["costs"].pop("morning")
    if "projectionCosts" in fuel:
        fuel["projectionCosts"].pop("morning")
    return dict(**conditions, control=overview(a), wildfire=overview(b),
                paired=paired_ticks(a, b), fuel=fuel)


def compare(control, wildfire):
    if (control / "local-source").exists() or (wildfire / "local-source").exists():
        return compare_local(control, wildfire)
    check_steam_pair(control, wildfire)
    period = 6 if (wildfire / "paired-ticks").exists() else 5
    reference = audit_trial(control, "control", period=period)
    trial = audit_trial(wildfire, "wildfire", period=period)
    conditions = paired_conditions(reference, trial, END)
    a, b = reference.rows, trial.rows
    fuel = trial.fuel()
    require(("membership" in fuel) == (wildfire / "watch-members").exists(), "Wrong membership build")
    return dict(**conditions, period=period, control=groups(a), wildfire=groups(b),
                fuel=fuel,
                hours=[day_profile(a), day_profile(b)], paired=paired_ticks(a, b))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("control", type=Path)
    parser.add_argument("wildfire", type=Path)
    args = parser.parse_args()
    print(json.dumps(compare(args.control, args.wildfire), indent=2))
