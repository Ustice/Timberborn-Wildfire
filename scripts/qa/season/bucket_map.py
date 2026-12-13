"""Export only the hill's fuel silhouette and observed burning intervals, after bucket.py compare."""
import json
from pathlib import Path
import sys

from bucket import frames, require, SECOND


def tile(i):
    x, y = i % 50, i // 50 % 50
    if 25 <= x <= 49 and 12 <= y <= 36:
        return x - 25 + (36 - y) * 25


def replay(path, counts):
    intervals = {}
    for step, cells in enumerate(frames(path)):
        active = [i for i, word in enumerate(cells) if word >= 8192]
        require(len(active) == counts[step], "Mismatched flame count")
        for key in sorted({tile(i) for i in active}):
            require(key is not None, "Footprint outside the hill")
            periods = intervals.setdefault(key, [])
            if periods and periods[-1] == step - 1:
                periods[-1] = step
            else:
                periods.extend([step, step])
    return [[key, *periods] for key, periods in intervals.items()]


def export(folder, cases):
    return [replay(folder / f"first-{t}.bin", cases[f"first-{t}"]["burning"]) for t in range(1, 11)]


if __name__ == "__main__":
    a, b, summary = map(Path, sys.argv[1:])
    rows = json.loads(summary.read_text())
    initial = next(frames(a / "recorded.bin"))
    fuel = {tile(i) for i, word in enumerate(initial) if word & 15 and word & 4096}
    data = dict(pine=tile(SECOND), fuel=sorted(fuel - {None}), runs=[export(a, rows[0]), export(b, rows[1])])
    print(json.dumps(data, separators=(",", ":")))
