"""Compare clearings and raised terrain under the same spark, wind and seeds."""
import argparse
import csv
import tempfile
from pathlib import Path
from statistics import median

from check import require
from containment import run, seeds

LAYOUTS = [(0, 0), (1, 0), (1, 1), (1, 3), (1, 5), (2, 0), (2, 3)]
WINDS = (0, 28, 50, 100)
SAMPLE = seeds("matched-ridge-v1")[:16]


def compare(rows):
    groups = {(width, height, wind): {} for width, height in LAYOUTS for wind in WINDS}
    for raw in rows:
        row = {k: int(v) for k, v in raw.items()}
        key = row["width"], row["height"], row["wind"]
        require(key in groups and row["seed"] not in groups[key], "Unexpected or repeated ridge trial")
        crossing, smoke = row["crossing"], row["smoke"]
        require(0 <= crossing <= 120 and 0 <= smoke <= 120 and (not crossing or smoke < crossing),
                "Only count smoke before a crossing")
        require(0 <= row["spent"] <= 28 * 3 * 8 and (crossing or not row["spent"]),
                "Downwind pine fuel loss disagrees with spread")
        groups[key][row["seed"]] = row
    require(all(set(samples) == set(SAMPLE) for samples in groups.values()), "Incomplete paired ridge trials")
    return groups


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Extracted Mac Wildfire folder")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="wildfire-ridge-") as temp:
        folder = Path(temp)
        (folder / "ridge-seeds").write_text("".join(f"{seed}\n" for seed in SAMPLE))
        run(folder, args.package.resolve())
        with (folder / "results.csv").open() as stream:
            groups = compare(csv.DictReader(stream))
    print(f"Trials per row: {len(SAMPLE)}")
    print("Width Height Wind% Crossed SmokeBeforeCrossing MedianFuelSpent StillBurning")
    for key, samples in groups.items():
        rows = samples.values()
        print(*key, sum(r["crossing"] > 0 for r in rows), sum(r["smoke"] > 0 for r in rows),
              median(r["spent"] for r in rows), sum(r["still"] > 0 for r in rows))


if __name__ == "__main__":
    main()
