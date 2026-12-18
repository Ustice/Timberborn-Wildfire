"""Measure how much added late-tick work will fit in a rendered frame."""
import argparse
import json
import re
from collections import defaultdict
from pathlib import Path
from statistics import median

from compare import audit, require, speed_groups


def measure(trace, delays):
    # audit() checks the clock and frame sequence independently. Here we
    # also require that each delay belongs to exactly one recorded interval.
    header, *frames = trace.splitlines()
    frequency = int(header.split()[1])
    samples = delays.splitlines()
    require(len(samples) == 288, "Incomplete budget trial")
    groups = defaultdict(list)
    _, previous, current, *_ = map(int, frames[0].split())
    for frame in frames[1:]:
        _, stamp, tick, *_ = map(int, frame.split())
        if tick != current:
            require(tick == current + 1 and tick <= len(samples), "Multiple ticks in a calibration frame")
            recorded, target, start, end = map(int, samples[current].split())
            require(recorded == tick and previous <= start <= end <= stamp, "Delay outside tick interval")
            phase = current % 16
            expected = 2 * ((3 * min(phase, 15 - phase) + current // 16) % 8)
            require(target == expected and (end - start) * 1000 >= target * frequency, "Wrong delay")
            groups[1 + current // 96, target].append(((end - start) * 1000 / frequency,
                                                      (stamp - previous) * 1000 / frequency))
            current = tick
        previous = stamp
    require(current == 288, "Missing final tick")
    results = []
    for (speed, target), pairs in sorted(groups.items()):
        actual, elapsed = zip(*pairs)
        results.append(dict(speed=speed, target=target, n=len(pairs), over25=sum(ms >= 25 for ms in elapsed),
                            medianFrame=round(median(elapsed), 2), maxDelay=round(max(actual), 3)))
    return results


def report(folder):
    source = (folder / "local-source").read_text()
    require(re.fullmatch("[0-9a-f]{64}", source) and (folder / "speed-sweep").read_text() == "96",
            "Expected local speed sweep")
    (display, version), rows = audit(folder, "control", 288, local_source=source, sweep=True, budget=True)
    groups = speed_groups(rows)
    results = measure((folder / "native.tsv").read_text(), (folder / "budget.tsv").read_text())
    return dict(display=display, version=version, collections=sum(g["gc"] for g in groups), results=results)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trial", type=Path)
    print(json.dumps(report(parser.parse_args().trial), indent=2))
