"""Check the relationships between complete runs after a Unity export."""
import csv
import sys
from pathlib import Path


def verify(path):
    runs = {}
    with path.open() as source:
        for row in csv.DictReader(source):
            key = (row.pop("trial"), float(row.pop("fraction")))
            runs.setdefault(key, []).append({k: float(v) for k, v in row.items()})
    dry, overhead, shallow, deep = (runs[name, 0] for name in
                                    ("Dry", "Overhead", "Shallow", "Immersion"))
    dirty = runs["Immersion", .65]
    for (name, fraction), rows in runs.items():
        assert [r["tick"] for r in rows] == list(range(20, 721, 20))
        for r in rows:
            mass = sum(r[k] for k in ("fuel", "smoke", "ash", "escaped"))
            assert abs(mass - 14) < .0001, (name, r)
            pollutant = sum(r[k] for k in ("ashContaminant", "airContaminant", "escapedContaminant"))
            assert abs(pollutant - fraction * (14 - r["fuel"])) < .0001
        for a, b in zip(rows, rows[1:]):
            assert b["fuel"] <= a["fuel"] and b["ash"] >= a["ash"] and b["escaped"] >= a["escaped"]
    for i in range(len(dry)):
        for field in ("fuel", "heat", "moisture", "rate", "smoke", "ash", "escaped"):
            assert dry[i][field] == overhead[i][field]
            assert deep[i][field] == dirty[i][field]
            if i < 18:
                assert shallow[i][field] == deep[i][field]
    assert dry[-1]["fuel"] == 0 and overhead[-1]["moisture"] == 0
    assert 0 == deep[18]["rate"] < shallow[18]["rate"] < overhead[18]["rate"]
    assert deep[-1]["ashX"] > 6 and deep[-1]["fuel"] > shallow[-1]["fuel"] > 0
    print("Verified water controls, mass balance, fallout and homogeneous contamination")


if __name__ == "__main__":
    verify(Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).with_name("tree.csv"))
