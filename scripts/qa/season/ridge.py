"""Compare clearings and raised terrain under the same spark, wind and seeds."""
import argparse
import csv
import tempfile
from pathlib import Path
from statistics import median

from check import require
from containment import run, seeds

# Cleared width, terrain height and whether a single pine remains in line with the spark.
LAYOUTS = [(0, 0, 0), (1, 0, 0), (1, 0, 1), (1, 1, 0), (1, 3, 0), (1, 5, 0), (2, 0, 0), (2, 3, 0)]
WINDS = (0, 28, 50, 100)
SAMPLE = seeds("matched-ridge-v1")[:16]


def compare(rows):
    groups = {(*layout, wind): {} for layout in LAYOUTS for wind in WINDS}
    for raw in rows:
        row = {k: int(v) for k, v in raw.items()}
        key = row["width"], row["height"], row["keepPine"], row["wind"]
        require(key in groups and row["seed"] not in groups[key], "Unexpected or repeated ridge trial")
        crossing, smoke = row["crossing"], row["smoke"]
        require(0 <= crossing <= 120 and 0 <= smoke <= 120 and (not crossing or smoke < crossing),
                "Only count smoke before a crossing")
        require(0 <= row["spent"] <= 28 * 3 * 8 and (crossing or not row["spent"]),
                "Downwind pine fuel loss disagrees with spread")
        base, crown = row["firstBase"], row["firstCrown"]
        require(0 <= base <= 120 and 0 <= crown <= 120, "Invalid pine ignition time")
        if row["width"] and not row["keepPine"]:
            require(not base and not crown, "Flame recorded in an empty strip")
        groups[key][row["seed"]] = row
    require(all(set(samples) == set(SAMPLE) for samples in groups.values()), "Incomplete paired ridge trials")
    return groups


def spread(rows):
    crossings = []
    crown_first = 0
    for row in rows:
        if row["crossing"]:
            crossings.append(row["crossing"])
        base, crown = row["firstBase"], row["firstCrown"]
        if crown and (not base or crown < base):
            crown_first += 1
    return len(crossings), median(crossings) if crossings else "-", crown_first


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
    print("Width Height KeepPine Wind% Crossed MedianCrossing CrownFirst SmokeBeforeCrossing MedianFuelSpent StillBurning")
    for key, samples in groups.items():
        rows = samples.values()
        print(*key, *spread(rows), sum(r["smoke"] > 0 for r in rows),
              median(r["spent"] for r in rows), sum(r["still"] > 0 for r in rows))


if __name__ == "__main__":
    main()
