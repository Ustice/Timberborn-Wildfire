"""Measure how much added late-tick work will fit in a rendered frame."""
import argparse
import json
import re
from collections import defaultdict
from pathlib import Path
from statistics import median

from recording import check_steam_pair
from compare import audit_trial, local_schedule, require, speed_groups
from frame_windows import read as read_frames, summary
from population import paired_population


def plan(tick, spread):
    index = tick - 1
    phase = index % 16
    target = 2 * ((3 * min(phase, 15 - phase) + index // 16) % 8)
    if spread and target and tick % 96:
        return [2] * (target // 2)
    return [target]


def windows(trace, delays, spread):
    # audit_trial() checks the clock and frame sequence independently. Keep all
    # frames until the next tick so a postponed stall still counts.
    header, *frames = trace.splitlines()
    frequency = int(header.split()[1])
    groups = defaultdict(list)
    _, previous, current, *_ = map(int, frames[0].split())
    for frame in frames[1:]:
        _, stamp, tick, *_ = map(int, frame.split())
        require(current <= tick <= current + 1, "Multiple ticks in a calibration frame")
        if tick:
            groups[tick].append((previous, stamp))
        current, previous = tick, stamp
    require(current == 288, "Missing final tick")
    samples = iter(delays.splitlines())
    for tick in range(1, 289):
        parts = plan(tick, spread)
        frames = groups[tick]
        require(len(frames) >= len(parts), "Insufficient frames before next tick")
        spent = 0
        for target, (before, after) in zip(parts, frames):
            line = next(samples, None)
            require(line, "Incomplete budget trial")
            recorded, count, start, end = map(int, line.split())
            require(recorded == tick and before <= start <= end <= after, "Delay outside tick interval")
            require(count == target and (end - start) * 1000 >= target * frequency, "Wrong delay")
            spent += end - start
        yield tick, sum(parts), spent * 1000 / frequency, [(b - a) * 1000 / frequency for a, b in frames]
    require(next(samples, None) is None, "Extra delays")


def measure(trace, delays, spread=False):
    groups = defaultdict(list)
    for tick, target, spent, frames in windows(trace, delays, spread):
        # The last tick of each speed runs unsliced in both trials.
        if tick % 96:
            groups[1 + (tick - 1) // 96, target].append((spent, frames))
    results = []
    for (speed, target), pairs in sorted(groups.items()):
        actual, windows_at_target = zip(*pairs)
        first = [frames[0] for frames in windows_at_target]
        results.append(dict(speed=speed, target=target, n=len(pairs), over25=sum(ms >= 25 for ms in first),
                            anyOver25=sum(max(frames) >= 25 for frames in windows_at_target),
                            medianFrame=round(median(first), 2), maxDelay=round(max(actual), 3)))
    return results


def add_frame_timing(results, frames, spread):
    groups = defaultdict(list)
    for window in frames:
        if window.tick % 96:
            key = 1 + (window.tick - 1) // 96, sum(plan(window.tick, spread))
            groups[key].append(window)
    for row in results:
        matched = groups.pop((row["speed"], row["target"]), [])
        require(len(matched) == row["n"], "Missing Unity calibration windows")
        row["unity"] = summary(matched)["unity"]
    require(not groups, "Unmatched Unity calibration windows")


def report(folder, spread):
    source = (folder / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", source) and (folder / "speed-sweep").read_text() == "96",
            "Expected local speed sweep")
    require((folder / "tick-budget").read_text() == ("spread" if spread else "1"), "Wrong budget mode")
    trial = audit_trial(folder, "control", 288, local_source=source, sweep=True, budget=True)
    groups = speed_groups(trial.rows)
    results = measure((folder / "native.tsv").read_text(), (folder / "budget.tsv").read_text(), spread)
    if (folder / "unity.tsv").exists():
        add_frame_timing(results, read_frames(folder, 288), spread)
    return dict(**trial.conditions, collections=sum(g["gc"] for g in groups), results=results)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("single", type=Path)
    parser.add_argument("spread", type=Path)
    args = parser.parse_args()
    require((args.single / "unity.tsv").is_file() == (args.spread / "unity.tsv").is_file(),
            "Mixed Unity frame recordings")
    check_steam_pair(args.single, args.spread, roles=("control", "control"))
    single, spread = report(args.single, False), report(args.spread, True)
    require(all(single[key] == spread[key] for key in ("display", "version", "graphics")) and
            (args.single / "local-source").read_text() == (args.spread / "local-source").read_text() and
            local_schedule(args.single) == local_schedule(args.spread), "Different calibration conditions")
    population = paired_population(args.single, args.spread)
    print(json.dumps(dict(single=single, spread=spread, population=population), indent=2))
