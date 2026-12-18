"""Compare a directional fan, wetting alone and mist over two archived streets."""
import argparse
import csv
import tempfile
from statistics import median
from pathlib import Path

from check import digest, require
from containment import idle, run, run_editor, seeds
from district import world

SOURCE = "025dcccb7672a89238418802b16bf368f12cb683591f04f728e0dccfdf65c9c8"
RECORDED = 2530023401
SAMPLE = seeds("street-fan-v1")[:32]
COLD = ("clean", "toxic", "cleanReverse", "toxicReverse")
SCENARIOS = ("hot", *COLD)
SENSOR = ("MistSensor", "MistCloud")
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


def treatments(repeated):
    cases = COLD if repeated else SCENARIOS
    methods = METHODS + ("WaterLate", "MistLate", *SENSOR) if repeated else METHODS
    return [(case, method) for case in cases for method in methods]


def compare(rows, sample, repeated=False):
    steps = 12 if repeated else 10
    results = {}
    for source in rows:
        row = dict(source)
        key = row.pop("scenario"), int(row.pop("seed")), row.pop("method")
        require(key not in results, "Duplicate airflow result")
        score = {name: int(value) for name, value in row.items()}
        require(min(score.values()) >= 0, "Negative measurement")
        require(score["allClear"] <= score["clearSteps"] <= steps and
                steps - score["clearSteps"] <= score["blocked"] <= 6*(steps - score["clearSteps"]) and
                score["networkBlocked"] >= score["blocked"] + score["near"] + score["far"] and
                score["tainted"] <= score["unsafeAir"] <= score["blocked"], "Inconsistent exposure")
        require(max(score["near"], score["far"]) <= steps - score["allClear"] and
                score["taintedEnds"] <= score["near"] + score["far"], "Inconsistent outlet")
        require(score["taintedAsh"] <= score["ash"], "Inconsistent fallout")
        require(score.get("emitted", 0) == (16 if repeated else 0), "Mismatched source dose")
        if repeated or "longest" in score:
            clear = score["allClear"]
            longest = score.get("longest", -1)
            require(0 <= longest <= clear <= longest * (steps - clear + 1), "Impossible clear interval")
        method = key[2]
        if method in SENSOR:
            mask = score.get("sprayMask", -1)
            require(0 <= mask < (1 << steps) and not (mask & 1 or mask & (mask >> 1) or mask & (mask >> 2)),
                    "Impossible sensor timing")
            pulses = mask.bit_count()
            require(score["wetBands"] <= 12 * pulses, "Excess wetting")
            require(score["captured"] <= (12 if method == "MistCloud" else 6) * pulses, "Excess capture")
        spray = method in ("Water", "Mist", "WaterLate", "MistLate", *SENSOR)
        require(method in ("Mist", "MistLate", *SENSOR) or score["captured"] == 0, "Unexpected precipitation")
        require(spray or score["wetBands"] == 0, "Unexpected wetting")
        require((not spray and method != "Off") or score["moved"] == 0, "Unpowered fan moved smoke")
        results[key] = score
    expected = {(case, seed, method) for case, method in treatments(repeated) for seed in [RECORDED, *sample]}
    require(results.keys() == expected, "Incomplete airflow comparison")
    return results


def summarize(file, repeated=False):
    with file.open() as stream:
        data = compare(csv.DictReader(stream), SAMPLE, repeated)
    print("Sample totals across", len(SAMPLE), "seeds. Last three columns use the recorded seed.")
    for case, method in treatments(repeated):
        controls = [data[case, seed, "Off"] for seed in SAMPLE]
        rows = [data[case, seed, method] for seed in SAMPLE]
        totals = {key: sum(r[key] for r in rows) for key in rows[0]}
        network = sum(a["networkBlocked"] - b["networkBlocked"] for a, b in zip(rows, controls))
        different = sum(a["flameSteps"] != b["flameSteps"] for a, b in zip(rows, controls))
        original = data[case, RECORDED, method]
        runs = [r["longest"] for r in rows if "longest" in r]
        print(case, method, "blocked", totals["blocked"], "open", totals["clearSteps"],
              "through", totals["allClear"], "network change", network,
              "ends", totals["near"], totals["far"], "fire changes", different,
              "sprays", sum(r["sprayMask"].bit_count() for r in rows),
              "wet", totals["wetBands"], "captured", totals["captured"],
              "ash", totals["ash"], totals["taintedAsh"], "heat", totals["heat"],
              "median longest", median(runs) if runs else None,
              "original", original["blocked"], original["near"], original["far"])


def crossings(rows, sample):
    trips = {}
    for row in rows:
        key = row["scenario"], int(row["seed"]), row["method"], row["entry"], int(row["launch"])
        require(key not in trips, "Duplicate departure")
        outcome, exposed = row["outcome"], int(row["exposed"])
        require(outcome in ("closed", "threw", "held") and exposed in (0, 1) and
                not (outcome == "closed" and exposed), "Invalid bucket outcome")
        trips[key] = outcome, exposed
    departures = [(end, tick) for end in ("near", "far") for tick in range(15)]
    expected = {(case, seed, method, end, tick) for case, method in treatments(True)
                for seed in [RECORDED, *sample] for end, tick in departures}
    require(trips.keys() == expected, "Incomplete crossings")
    for (case, seed, method, end, tick), outcome in trips.items():
        if method in ("Water", "WaterLate"):
            require(trips[case, seed, "Off", end, tick] == outcome, "Wetting alone changed a smoke-only trip")
    totals = {}
    for case, method in treatments(True):
        results = [trips[case, seed, method, end, tick] for seed in sample for end, tick in departures]
        totals[case, method] = {name: sum(outcome == name for outcome, _ in results)
                                for name in ("closed", "threw", "held")}
        totals[case, method]["exposed"] = sum(exposed for _, exposed in results)
    return totals


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Extracted Mac Wildfire folder")
    parser.add_argument("source", type=Path, help="Private drought save at step 16420")
    parser.add_argument("--repeated", action="store_true", help="Feed four equal smoke pulses and vary spray timing")
    parser.add_argument("--crossings", action="store_true", help="Replay repeated smoke through native bucket walks")
    args = parser.parse_args()
    if args.crossings and not args.repeated:
        parser.error("--crossings requires --repeated")
    idle()
    folder = Path(tempfile.mkdtemp(prefix="wildfire-airflow-"))
    print("Private working directory", folder, flush=True)
    prepare(folder, args.source)
    if args.repeated:
        (folder/"repeat-smoke").touch()
    if args.crossings:
        (folder / "crossings").touch()
    run(folder, args.package.resolve())
    summarize(folder/"results.csv", args.repeated)
    if args.crossings:
        trip = folder / "volunteers"
        trip.mkdir()
        (folder / "street.csv").rename(trip / "street.csv")
        run_editor(trip, args.package.resolve(), "native", "BENCH complete street", NATIVE_PHASE="street")
        with (trip / "walk.csv").open() as stream:
            for (case, method), counts in crossings(csv.DictReader(stream), SAMPLE).items():
                print("Crossings", case, method, counts)


if __name__ == "__main__":
    main()
