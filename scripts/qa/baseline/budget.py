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
from population import paired_population, read_population


def plan(tick, spread):
    index = tick - 1
    phase = index % 16
    target = 2 * ((3 * min(phase, 15 - phase) + index // 16) % 8)
    if spread and target and tick % 96:
        return [2] * (target // 2)
    return [target]


def paired_spread(tick):
    block, offset = divmod(tick - 1, 16)
    target, = plan(tick, False)
    split_first = (block + target // 4) % 2 == 1
    return (offset < 8) == split_first


def windows(trace, delays, parts_at):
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
        parts = parts_at(tick)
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
    for tick, target, spent, frames in windows(trace, delays, lambda t: plan(t, spread)):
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


def audit_budget(folder, mode):
    source = (folder / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", source) and (folder / "speed-sweep").read_text() == "96",
            "Expected local speed sweep")
    require((folder / "tick-budget").read_text() == mode, "Wrong budget mode")
    return audit_trial(folder, "control", 288, local_source=source, sweep=True, budget=True)


def conditions(trial):
    return dict(**trial.conditions, collections=sum(g["gc"] for g in speed_groups(trial.rows)))


def report(folder, spread):
    trial = audit_budget(folder, "spread" if spread else "1")
    results = measure((folder / "native.tsv").read_text(), (folder / "budget.tsv").read_text(), spread)
    if (folder / "unity.tsv").exists():
        add_frame_timing(results, read_frames(folder, 288), spread)
    return dict(**conditions(trial), results=results)


def paired_results(frames, residents, work, collected):
    """Each block mirrors eight delays. Keep both whole windows or neither."""
    require(len(frames) == 287 and all(w.tick == t for t, w in enumerate(frames, 1)),
            "Invalid calibration window alignment")
    groups = defaultdict(list)
    excluded = defaultdict(int)
    for start in range(1, 289, 16):
        for i in range(8):
            left, right = start + i, start + 15 - i
            if right % 96 == 0:
                continue  # Speed change. No complete window for the last tick.
            target, = plan(left, False)
            key = 1 + left // 96, target
            if (left in collected or right in collected or
                    residents[left] != residents[right] or work[left] != work[right]):
                excluded[key] += 1
                continue
            a, b = frames[left - 1], frames[right - 1]
            groups[key].append((b, a) if paired_spread(left) else (a, b))

    results = []
    for speed, target in sorted(groups.keys() | excluded.keys()):
        pairs = groups[speed, target]
        differences = [a.peak - b.peak for a, b in pairs]
        results.append(dict(speed=speed, target=target, pairs=len(pairs), excluded=excluded[speed, target],
                            singleFirst=sum(a.tick < b.tick for a, b in pairs),
                            singleOnly=sum(a.peak >= 25 > b.peak for a, b in pairs),
                            spreadOnly=sum(b.peak >= 25 > a.peak for a, b in pairs),
                            both=sum(min(a.peak, b.peak) >= 25 for a, b in pairs),
                            medianPeakSavingMs=round(median(differences), 3) if pairs else None))
    return results


def paired_report(folder):
    trial = audit_budget(folder, "budget-pairs")
    residents = read_population(folder, end=288)
    require(residents is not None, "Missing calibration population")
    _, work = local_schedule(folder)
    samples = windows((folder / "native.tsv").read_text(), (folder / "budget.tsv").read_text(),
                      lambda t: plan(t, paired_spread(t)))
    overrun = max(spent - target for _, target, spent, _ in samples)
    # An interval without a new tick still belongs to the preceding window.
    collected = {row.last for row in trial.rows if row.collections}
    results = paired_results(read_frames(folder, 288), residents, work, collected)
    return dict(**conditions(trial), collectionTicks=sorted(collected),
                maxOverrunMs=round(overrun, 3), results=results)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("single", type=Path)
    parser.add_argument("spread", type=Path, nargs="?")
    args = parser.parse_args()
    if args.spread is None:
        print(json.dumps(paired_report(args.single), indent=2))
        raise SystemExit
    require((args.single / "unity.tsv").is_file() == (args.spread / "unity.tsv").is_file(),
            "Mixed Unity frame recordings")
    check_steam_pair(args.single, args.spread, roles=("control", "control"))
    single, spread = report(args.single, False), report(args.spread, True)
    require(all(single[key] == spread[key] for key in ("display", "version", "graphics")) and
            (args.single / "local-source").read_text() == (args.spread / "local-source").read_text() and
            local_schedule(args.single) == local_schedule(args.spread), "Different calibration conditions")
    population = paired_population(args.single, args.spread)
    print(json.dumps(dict(single=single, spread=spread, population=population), indent=2))
