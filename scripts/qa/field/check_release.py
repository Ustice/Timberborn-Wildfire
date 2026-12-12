"""Compare the two native channel releases against abrupt-drain controls."""
import csv
from pathlib import Path
from statistics import median

root = Path(__file__).parent
with (root / "release.csv").open() as source:
    controls = list(csv.DictReader(source))
assert len(controls) == 2
for mode, tick, control in zip(("early","late"), (144,312), controls):
    rows = [line.split() for line in (root / f"{mode}.trace").read_text().splitlines()]
    assert [(row[0], int(row[1])) for row in rows] == [("True", t) for t in range(24,2401,24)]
    contact = {int(row[1]): float(row[2]) for row in rows}
    assert all(value == 0 for t,value in contact.items() if t <= tick)
    assert all(3.9 < value <= 4 for t,value in contact.items() if tick < t <= tick+480)
    drained = next(t for t,value in contact.items() if t > tick+480 and value == 0)
    assert all(value == 0 for t,value in contact.items() if t >= drained)
    breach = next((int(row[1])/40 for row in rows if float(row[5]) > 0), None)
    assert float(control["start_s"]) == tick/40 and float(control["duration_s"]) == 12
    print(mode, "dry at", drained/40, "first loss", breach, "native", rows[-1][5],
          "abrupt", control["far_spent"], "median ms", median(float(row[6]) for row in rows))

with (root / "mean.csv").open() as source:
    replay = list(csv.DictReader(source))
assert len(replay) == 200
for mode in ("early", "late"):
    samples = [r for r in replay if r["mode"] == mode]
    assert [int(r["tick"]) for r in samples] == list(range(24,2401,24))
    native = [row.split() for row in (root / f"{mode}.trace").read_text().splitlines()]
    first_native = next((int(row[1]) for row in native if float(row[5]) > 0), None)
    first_replay = next((int(r["tick"]) for r in samples if float(r["far_spent"]) > 0), None)
    assert first_native == first_replay
    assert float(native[-1][5]) == float(samples[-1]["far_spent"])
