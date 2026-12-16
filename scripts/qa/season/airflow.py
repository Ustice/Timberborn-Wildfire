"""Compare a directional fan, wetting alone and mist over two archived streets."""
import argparse
import csv
import tempfile
from pathlib import Path

from check import digest, require
from containment import idle, run, seeds
from district import world

SOURCE = "025dcccb7672a89238418802b16bf368f12cb683591f04f728e0dccfdf65c9c8"
RECORDED = 2530023401
SAMPLE = seeds("street-fan-v1")[:32]
SCENARIOS = ("hot", "clean", "toxic", "cleanReverse", "toxicReverse")
METHODS = ("Off", "NearLow", "FarLow", "NearHigh", "FarHigh", "Water", "Mist")


def prepare(folder, source):
    require(digest(source) == SOURCE, "Expected the archived drought fire at step 16420")
    save = world(source)
    paths = {tuple(e["Components"]["BlockObject"]["Coordinates"][k] for k in "XYZ")
             for e in save["Entities"] if e["Template"] == "Path"}
    for x, y, z in ((36, 18, 4), (19, 23, 3)):
        require(all((x, y + j, z) in paths for j in range(8)), "Missing path")
    indices = sorted(x + 50*(y + 50*z) for x, y, z in paths)
    (folder/"paths").write_text("".join(f"{i}\n" for i in indices))
    state = save["Singletons"]
    (folder/"field").write_text(state["WildfireRuntime"]["Snapshot"])
    wind = state["WindService"]
    heading = wind["WindDirection"]
    (folder/"wind").write_text(f"{heading['X']} {heading['Y']} {wind['WindStrength']}")
    (folder/"airflow-seeds").write_text("".join(f"{seed}\n" for seed in SAMPLE))


def compare(rows, sample):
    results = {}
    for source in rows:
        row = dict(source)
        key = row.pop("scenario"), int(row.pop("seed")), row.pop("method")
        require(key not in results, "Duplicate airflow result")
        score = {name: int(value) for name, value in row.items()}
        require(min(score.values()) >= 0, "Negative measurement")
        require(score["allClear"] <= score["clearSteps"] <= 10 and
                10 - score["clearSteps"] <= score["blocked"] <= 6*(10 - score["clearSteps"]) and
                score["networkBlocked"] >= score["blocked"] + score["near"] + score["far"] and
                score["tainted"] <= score["unsafeAir"] <= score["blocked"], "Inconsistent exposure")
        require(max(score["near"], score["far"]) <= 10 - score["allClear"] and
                score["taintedEnds"] <= score["near"] + score["far"], "Inconsistent outlet")
        require(score["taintedAsh"] <= score["ash"], "Inconsistent fallout")
        require(key[2] == "Mist" or score["captured"] == 0, "Unexpected precipitation")
        require(key[2] in ("Water", "Mist") or score["wetBands"] == 0, "Unexpected wetting")
        require(key[2] not in ("Off", "Water", "Mist") or score["moved"] == 0, "Unpowered fan moved smoke")
        results[key] = score
    expected = {(case, seed, method) for case in SCENARIOS for seed in [RECORDED, *sample] for method in METHODS}
    require(results.keys() == expected, "Incomplete airflow comparison")
    return results


def summarize(file):
    with file.open() as stream:
        data = compare(csv.DictReader(stream), SAMPLE)
    print("Sample totals across", len(SAMPLE), "seeds. Last three columns use the recorded seed.")
    for case in SCENARIOS:
        controls = [data[case, seed, "Off"] for seed in SAMPLE]
        for method in METHODS:
            rows = [data[case, seed, method] for seed in SAMPLE]
            totals = {key: sum(r[key] for r in rows) for key in rows[0]}
            network = sum(a["networkBlocked"] - b["networkBlocked"] for a, b in zip(rows, controls))
            different = sum(a["flameSteps"] != b["flameSteps"] for a, b in zip(rows, controls))
            original = data[case, RECORDED, method]
            print(case, method, "blocked", totals["blocked"], "open", totals["clearSteps"],
                  "through", totals["allClear"], "network change", network,
                  "ends", totals["near"], totals["far"], "fire changes", different,
                  "wet", totals["wetBands"], "captured", totals["captured"],
                  "ash", totals["ash"], totals["taintedAsh"], "heat", totals["heat"],
                  "original", original["blocked"], original["near"], original["far"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Extracted Mac Wildfire folder")
    parser.add_argument("source", type=Path, help="Private drought save at step 16420")
    args = parser.parse_args()
    idle()
    folder = Path(tempfile.mkdtemp(prefix="wildfire-airflow-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, args.source)
    run(folder, args.package.resolve())
    summarize(folder/"results.csv")


if __name__ == "__main__":
    main()
