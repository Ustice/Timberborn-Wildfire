"""Validate matched source partitions and export the public 16 x 8 ash maps."""

import csv
import json
import math
import sys
from pathlib import Path


def read_cases(path, keys, expected):
    cases = {name: {} for name in ("spark", "others", "all", "clean")}
    with path.open() as file:
        for row in csv.DictReader(file):
            rows = cases[row.pop("case")]
            key = tuple(int(row.pop(k)) for k in keys)
            assert key not in rows, key
            rows[key] = {k: float(value) for k, value in row.items()}
            assert all(math.isfinite(v) and v >= 0 for v in rows[key].values())
    assert all(rows.keys() == expected for rows in cases.values())
    return cases


def partition(cases, fields, tolerance):
    worst = 0
    for key, row in cases["all"].items():
        for total, tag in fields:
            assert row[tag] == row[total]
            assert cases["clean"][key][tag] == 0
            assert all(rows[key][total] == row[total] for rows in cases.values())
            parts = [cases[name][key][tag] for name in ("spark", "others")]
            assert max(parts) <= row[total] + tolerance
            worst = max(worst, abs(sum(parts) - row[total]))
    assert worst < tolerance, worst
    return worst


def audit(root, sites):
    assert (root / "run.log").read_text().count("TRACE 47200 native tree samples matched") == 4
    assert int((root / "spark-tile").read_text()) == 101
    assert int((root / "weather-start").read_text()) == 240
    sums = read_cases(root / "ash.csv", ["tick"], {(t,) for t in range(10, 801, 10)})
    fields = ["fuel", "air", "ash", "escape"]
    residual = partition(sums, [(k, "tagged_" + k) for k in fields], 1e-4)
    balance = max(abs(r[k + "fuel"] - sum(r[k + f] for f in fields[1:]))
                  for rows in sums.values() for r in rows.values() for k in ("", "tagged_"))
    assert balance < .001, balance
    frames = range(50, 801, 50)
    cells = [(i % 16, i // 16) for i in range(128)]
    maps = read_cases(root / "deposits.csv", ["tick", "x", "y"],
                      {(t, x, y) for t in frames for x, y in cells})
    error = partition(maps, [("ash", "tagged")], 1e-5)
    for case, rows in maps.items():
        for t in frames:
            for field, total in (("ash", "ash"), ("tagged", "tagged_ash")):
                values = [rows[t, x, y][field] for x, y in cells]
                assert abs(sum(values) - sums[case][t,][total]) < 1e-8
                if t > 50:
                    assert all(v >= rows[t-50, x, y][field] for v, (x, y) in zip(values, cells))
    result = []
    for t in frames:
        frame = sums["spark"][t,]
        rows = [maps["spark"][t, x, y] for x, y in cells]
        # Integer millionths preserve small deposits without shipping the study logs.
        result.append({**{k: round(v, 6) for k, v in frame.items()},
                       "tiles": [[round(r[k]*1e6) for r in rows] for k in ("ash", "tagged")]})
    print(root.name, "mass error", balance, "partition", residual, "cell error", error)
    print(frame, "off spark", frame["tagged_ash"] - rows[101]["tagged"],
          "empty tiles", sum(r["ash"] for i, r in enumerate(rows) if i not in sites))
    return result


def main(low, high, dry):
    with Path(low, "trees.csv").open() as file:
        sites = [int(row["tile"]) for row in csv.DictReader(file) if row["step"] == "4"]
    assert len(set(sites)) == len(sites) == 59 and 101 in sites
    data = {"sites": sites}
    for key, directory in zip(("low", "high", "dry"), (low, high, dry)):
        data[key] = audit(Path(directory), sites)
    output = "const fallout = " + json.dumps(data, separators=(",", ":")) + ";\n"
    Path(__file__).with_name("ash-data.js").write_text(output)


if __name__ == "__main__":
    main(*sys.argv[1:])
