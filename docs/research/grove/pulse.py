"""Validate the complete experiment and embed the mobile lookup table."""
import csv
import itertools
import json
import sys
from pathlib import Path

folder = Path(__file__).parent
raw = Path(sys.argv[1]).read_text()
rows = list(csv.DictReader(raw.splitlines()))
durations = [0, 1, 2, 4, 8, 12, 16, 24]
cases = list(itertools.product([4, 8], [.25, 1], durations))
assert len(rows) == len(cases)
losses = {}
for row, (start, depth, duration) in zip(rows, cases):
    assert (int(row["start_s"]), float(row["depth"]), int(row["duration_s"])) == (start, depth, duration)
    strip, far = float(row["strip_spent"]), float(row["far_spent"])
    assert 0 <= strip <= 56 and 0 <= far <= 378
    if not duration:
        assert (strip, far) == (56, 378)
    losses.setdefault(duration, []).append(far)
page = folder / "index.html"
before, rest = page.read_text().split("const pulses=")
_, after = rest.split("\n", 1)
page.write_text(before + "const pulses=" + json.dumps(losses) + "\n" + after)
(folder / "pulse.csv").write_text(raw)
