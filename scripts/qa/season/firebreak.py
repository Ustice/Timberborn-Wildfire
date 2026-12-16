"""Test the two Lakes saplings against both observed weather and clock settings."""
import argparse
import csv
import tempfile
from pathlib import Path
from statistics import median

from check import require
from containment import idle, run, seeds
from district import world

FIELDS = ("stand", "clearX", "clearY", "clearBoth", "gap")
CLOCKS = {"stand": 123, "gap": 117}
RECORDED = 3522257393
SAMPLE = seeds("Lakes-boundary-v1")[:32]


def prepare(folder, name, source):
    state = world(source)["Singletons"]
    (folder / name).write_text(state["WildfireRuntime"]["Snapshot"])
    weather = state["WindService"]
    heading = weather["WindDirection"]
    (folder / f"{name}.wind").write_text(f"{heading['X']} {heading['Y']} {weather['WindStrength']}")


def compare(rows, sample):
    results = {}
    for row in rows:
        field, weather, seed = row["field"], row["weather"], int(row["seed"])
        key = (field, weather, seed)
        require(key not in results, "Repeated branch")
        require(weather in CLOCKS and int(row["tick"]) == CLOCKS[weather], "Wrong clock")
        values = {k: int(v) for k, v in row.items() if k not in ("field", "weather", "seed")}
        require((values["firstSpread"] > 0) == (values["columns"] > 1), "Spread and reached columns disagree")
        results[key] = values
    expected = {(field, weather, seed) for field in FIELDS for weather in CLOCKS for seed in [RECORDED, *sample]}
    require(results.keys() == expected, "Incomplete or unexpected firebreak matrix")
    for weather in CLOCKS:
        for seed in [RECORDED, *sample]:
            require(results["gap", weather, seed] == results["clearBoth", weather, seed],
                    "Clearing the two saplings did not reproduce the recorded gap field's fire metrics")
    return results


def summarize(file):
    with file.open() as stream:
        data = compare(csv.DictReader(stream), SAMPLE)
    for weather in CLOCKS:
        print("Opening wind and clock", weather)
        for field in FIELDS:
            actual = data[field, weather, RECORDED]
            trials = [data[field, weather, seed] for seed in SAMPLE]
            spread = [row["firstSpread"] for row in trials if row["firstSpread"]]
            print(field, "linked", actual["linked"], "recorded seed columns", actual["columns"],
                  "sample spread", len(spread), "of", len(trials),
                  "median first spread", median(spread) if spread else "none",
                  "median columns", median(row["columns"] for row in trials),
                  "still burning", sum(row["remaining"] > 0 for row in trials))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Extracted Mac Wildfire folder")
    parser.add_argument("stand", type=Path, help="Private Lakes save before step 124 with both saplings")
    parser.add_argument("gap", type=Path, help="Private Lakes save before step 118 after both removals")
    args = parser.parse_args()
    idle()
    folder = Path(tempfile.mkdtemp(prefix="wildfire-firebreak-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, "stand", args.stand)
    prepare(folder, "gap", args.gap)
    (folder / "firebreak-seeds").write_text("".join(f"{seed}\n" for seed in SAMPLE))
    run(folder, args.package.resolve())
    summarize(folder / "results.csv")


if __name__ == "__main__":
    main()
